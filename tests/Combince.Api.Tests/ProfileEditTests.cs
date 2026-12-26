using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using SkiaSharp;

namespace Combince.Api.Tests;

[Collection("api")]
public class ProfileEditTests
{
    private readonly ApiFactory _f;
    public ProfileEditTests(ApiFactory f) => _f = f;

    private static MultipartFormDataContent PictureForm(byte[] bytes, string contentType = "image/jpeg")
    {
        var form = new MultipartFormDataContent();
        var fc = new ByteArrayContent(bytes);
        fc.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(fc, "file", "avatar.jpg");
        return form;
    }

    [Fact]
    public async Task Username_change_is_lowercased_and_visible_in_profile_and_followers()
    {
        var a = await _f.CreateUserAsync();
        var b = await _f.CreateUserAsync();
        await Helpers.Eventually(async () => (await a.Client.PostAsJsonAsync("/api/social/follows", new { followingId = b.Id })).IsSuccessStatusCode);

        var newName = ("New_" + Guid.NewGuid().ToString("N"))[..20];
        var res = await a.Client.PutAsJsonAsync("/api/users/profile", new { username = newName, fullName = "Yeni Ad" });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        var profile = await (await a.Client.GetAsync($"/api/users/profile/{a.Id}")).Json();
        Assert.Equal(newName.ToLowerInvariant(), profile.GetProperty("username").GetString());
        Assert.Equal("Yeni Ad", profile.GetProperty("fullName").GetString());

        // Social modülündeki kopya olayla güncellenir
        await Helpers.Eventually(async () =>
        {
            var followers = await (await b.Client.GetAsync($"/api/social/follows/{b.Id}/followers?pageSize=50")).Json();
            return followers.ToString().Contains(newName.ToLowerInvariant());
        });
    }

    [Fact]
    public async Task Taken_or_invalid_username_is_rejected()
    {
        var a = await _f.CreateUserAsync();
        var b = await _f.CreateUserAsync();

        var taken = await a.Client.PutAsJsonAsync("/api/users/profile", new { username = b.Username });
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);

        var invalid = await a.Client.PutAsJsonAsync("/api/users/profile", new { username = "a b!" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        // Kendi adını tekrar göndermek sorun değil
        var same = await a.Client.PutAsJsonAsync("/api/users/profile", new { username = a.Username });
        Assert.Equal(HttpStatusCode.OK, same.StatusCode);
    }

    [Fact]
    public async Task Partial_update_keeps_other_fields()
    {
        var a = await _f.CreateUserAsync();
        Assert.Equal(HttpStatusCode.OK, (await a.Client.PutAsJsonAsync("/api/users/profile", new { fullName = "Ad", bio = "Merhaba" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.Client.PutAsJsonAsync("/api/users/profile", new { bio = "Yeni bio" })).StatusCode);

        var profile = await (await a.Client.GetAsync($"/api/users/profile/{a.Id}")).Json();
        Assert.Equal("Ad", profile.GetProperty("fullName").GetString());
        Assert.Equal("Yeni bio", profile.GetProperty("bio").GetString());
    }

    [Fact]
    public async Task Profile_picture_is_cropped_square_webp_and_shown_on_posts()
    {
        var a = await _f.CreateUserAsync();
        var res = await a.Client.PostAsync("/api/users/profile/picture", PictureForm(TestMedia.Image(1200, 800)));
        var json = await res.Json();
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        var url = json.GetProperty("profilePictureUrl").GetString()!;
        Assert.StartsWith("http://cdn.test/media/avatars/", url);
        Assert.EndsWith(".webp", url);

        var img = await _f.CreateClient().GetAsync(new Uri(url).PathAndQuery);
        Assert.Equal(HttpStatusCode.OK, img.StatusCode);
        using var bmp = SKBitmap.Decode(await img.Content.ReadAsByteArrayAsync());
        Assert.Equal(512, bmp.Width);
        Assert.Equal(512, bmp.Height);

        var profile = await (await a.Client.GetAsync($"/api/users/profile/{a.Id}")).Json();
        Assert.Equal(url, profile.GetProperty("profilePictureUrl").GetString());

        var postId = await a.CreateImagePostAsync();
        var post = await a.Client.GetPostAsync(postId);
        Assert.Equal(url, post.GetProperty("userAvatarUrl").GetString());
    }

    [Fact]
    public async Task Non_image_profile_picture_is_rejected()
    {
        var a = await _f.CreateUserAsync();
        var res = await a.Client.PostAsync("/api/users/profile/picture", PictureForm("not an image at all, just text"u8.ToArray(), "image/jpeg"));
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, res.StatusCode);
    }
    [Fact]
    public async Task Profile_counts_distinct_people_who_rated_the_users_posts()
    {
        var owner = await _f.CreateUserAsync();
        var v1 = await _f.CreateUserAsync();
        var v2 = await _f.CreateUserAsync();
        var p1 = await owner.CreateImagePostAsync();
        var p2 = await owner.CreateImagePostAsync();

        // v1 iki posta, v2 bir posta puan veriyor: 3 oy ama 2 kişi
        foreach (var (voter, post) in new[] { (v1, p1), (v1, p2), (v2, p1) })
            Assert.True((await voter.Client.PostAsJsonAsync("/api/ratings", new { postId = post, score = 8 })).IsSuccessStatusCode);

        var profile = await (await v1.Client.GetAsync($"/api/users/profile/{owner.Id}")).Json();
        Assert.Equal(2, profile.GetProperty("ratersCount").GetInt32());
    }
}
