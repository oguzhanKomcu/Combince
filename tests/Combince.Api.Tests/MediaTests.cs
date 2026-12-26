using System.Net;
using SkiaSharp;

namespace Combince.Api.Tests;

[Collection("api")]
public class MediaTests
{
    private readonly ApiFactory _f;
    public MediaTests(ApiFactory f) => _f = f;

    [Fact]
    public async Task Image_upload_is_converted_to_webp_with_thumbnail_dimensions_and_color()
    {
        var u = await _f.CreateUserAsync();
        var res = await u.Client.PostAsync("/api/Posts", Helpers.PostForm(TestMedia.Image(3000, 4000), "big.jpg", "image/jpeg"));
        var json = await res.Json();
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        // Gösterim sürümü 1440px'e küçültülmüş olmalı, oran korunmalı
        Assert.Equal(1080, json.GetProperty("width").GetInt32());
        Assert.Equal(1440, json.GetProperty("height").GetInt32());
        Assert.False(json.GetProperty("isVideo").GetBoolean());
        Assert.Matches("^#[0-9A-F]{6}$", json.GetProperty("placeholderColor").GetString());

        var mediaUrl = json.GetProperty("mediaUrl").GetString()!;
        var thumbUrl = json.GetProperty("thumbnailUrl").GetString()!;
        Assert.StartsWith("http://cdn.test/media/posts/", mediaUrl);
        Assert.EndsWith(".webp", mediaUrl);
        Assert.EndsWith("_t.webp", thumbUrl);

        // Dosyalar sunuluyor mu + 1 yıllık immutable önbellek başlığı
        var anon = _f.CreateClient();
        var thumbRes = await anon.GetAsync(new Uri(thumbUrl).PathAndQuery);
        Assert.Equal(HttpStatusCode.OK, thumbRes.StatusCode);
        Assert.Equal("image/webp", thumbRes.Content.Headers.ContentType?.MediaType);
        Assert.Contains("immutable", thumbRes.Headers.CacheControl?.ToString());

        var thumbBytes = await thumbRes.Content.ReadAsByteArrayAsync();
        using var thumb = SKBitmap.Decode(thumbBytes);
        Assert.Equal(480, Math.Max(thumb.Width, thumb.Height));
        Assert.True(thumbBytes.Length < 60_000, $"küçük resim çok büyük: {thumbBytes.Length} bayt");
    }

    [Fact]
    public async Task Png_is_accepted()
    {
        var u = await _f.CreateUserAsync();
        var res = await u.Client.PostAsync("/api/Posts", Helpers.PostForm(TestMedia.Image(800, 800, SKEncodedImageFormat.Png), "a.png", "image/png"));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    [Fact]
    public async Task Fake_image_with_jpg_extension_is_rejected_by_signature()
    {
        var u = await _f.CreateUserAsync();
        var fake = "MZ this is actually an exe"u8.ToArray().Concat(new byte[2000]).ToArray();
        var res = await u.Client.PostAsync("/api/Posts", Helpers.PostForm(fake, "photo.jpg", "image/jpeg"));
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, res.StatusCode);
    }

    [Fact]
    public async Task Too_small_and_extreme_aspect_ratio_images_are_rejected()
    {
        var u = await _f.CreateUserAsync();
        var small = await u.Client.PostAsync("/api/Posts", Helpers.PostForm(TestMedia.Image(200, 200), "s.jpg", "image/jpeg"));
        Assert.Equal(HttpStatusCode.BadRequest, small.StatusCode);

        var banner = await u.Client.PostAsync("/api/Posts", Helpers.PostForm(TestMedia.Image(2400, 400), "b.jpg", "image/jpeg"));
        Assert.Equal(HttpStatusCode.BadRequest, banner.StatusCode);
    }

    [Fact]
    public async Task Upload_requires_login()
    {
        var anon = _f.CreateClient();
        var res = await anon.PostAsync("/api/Posts", Helpers.PostForm(TestMedia.Image(800, 1000), "a.jpg", "image/jpeg"));
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Description_and_tag_rules_are_enforced_and_tags_normalized()
    {
        var u = await _f.CreateUserAsync();
        var longDesc = await u.Client.PostAsync("/api/Posts",
            Helpers.PostForm(TestMedia.Image(800, 1000), "a.jpg", "image/jpeg", description: new string('x', 2201)));
        Assert.Equal(HttpStatusCode.BadRequest, longDesc.StatusCode);

        var tooMany = await u.Client.PostAsync("/api/Posts",
            Helpers.PostForm(TestMedia.Image(800, 1000), "a.jpg", "image/jpeg", tags: Enumerable.Range(0, 11).Select(i => $"t{i}").ToArray()));
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);

        var id = await u.CreateImagePostAsync(tags: new[] { "#OOTD", "ootd", "Sokak Stili", "#İstanbul" });
        var post = await u.Client.GetPostAsync(id);
        var tags = post.GetProperty("tags").EnumerateArray().Select(t => t.GetString()).ToArray();
        Assert.Equal(new[] { "ootd", "sokak", "stili", "istanbul" }, tags);
    }

    [Fact]
    public async Task Video_upload_gets_poster_duration_and_dimensions()
    {
        if (!TestMedia.FfmpegAvailable()) return; // ffmpeg yoksa atla
        var u = await _f.CreateUserAsync();
        var res = await u.Client.PostAsync("/api/Posts", Helpers.PostForm(TestMedia.Video(3), "v.mp4", "video/mp4"));
        var json = await res.Json();
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.True(json.GetProperty("isVideo").GetBoolean());
        Assert.Equal(360, json.GetProperty("width").GetInt32());
        Assert.Equal(640, json.GetProperty("height").GetInt32());
        Assert.InRange(json.GetProperty("durationSeconds").GetDouble(), 2.5, 3.5);
        Assert.EndsWith(".mp4", json.GetProperty("mediaUrl").GetString());
        Assert.EndsWith("_t.webp", json.GetProperty("thumbnailUrl").GetString());

        // Video ileri sarma için Range isteği desteklenmeli
        var anon = _f.CreateClient();
        var req = new HttpRequestMessage(HttpMethod.Get, new Uri(json.GetProperty("mediaUrl").GetString()!).PathAndQuery);
        req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(0, 1023);
        var range = await anon.SendAsync(req);
        Assert.Equal(HttpStatusCode.PartialContent, range.StatusCode);
    }

    [Fact]
    public async Task Video_longer_than_60_seconds_is_rejected()
    {
        if (!TestMedia.FfmpegAvailable()) return;
        var u = await _f.CreateUserAsync();
        var res = await u.Client.PostAsync("/api/Posts", Helpers.PostForm(TestMedia.Video(62, 160, 284), "long.mp4", "video/mp4"));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("60", (await res.Json()).GetProperty("detail").GetString());
    }
}
