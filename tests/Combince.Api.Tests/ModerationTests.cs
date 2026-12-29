using System.Net;
using System.Net.Http.Json;
using Combince.Modules.Posts.Core.Abstractions;
using Combince.Modules.Posts.Core.Entities;
using Combince.Modules.Posts.Infrastructure.Moderation;
using Combince.Shared.Core.Moderation;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Combince.Api.Tests;

public class ContentFilterTests
{
    [Theory]
    [InlineData("amk")]
    [InlineData("Siktir git")]
    [InlineData("SİKTİR")]
    [InlineData("s1kt1r")]
    [InlineData("siiiiiktir lan")]
    [InlineData("s.i.k.t.i.r")]
    [InlineData("a m k")]
    [InlineData("orospuçocuğu")]
    [InlineData("#amınakoyim")]
    [InlineData("ne güzel ama yarraaak gibi olmuş")]
    [InlineData("si\u200Bktir")]
    [InlineData("what the fuck")]
    [InlineData("FUCKING great")]
    [InlineData("fuuuuck")]
    [InlineData("you are a b1tch")]
    [InlineData("mk cocuguu")]
    [InlineData("MKK")]
    [InlineData("sg lan")]
    [InlineData("siktiğimin")]
    [InlineData("oç")]
    [InlineData("du bist ein Arschloch")]
    [InlineData("hijo de puta")]
    [InlineData("putain de merde")]
    [InlineData("vaffanculo")]
    [InlineData("сука блять")]
    [InlineData("пиздец")]
    public void Blocks_profanity_and_common_evasions(string text)
    {
        Assert.False(ContentFilter.IsClean(text), $"Yakalanmadı: {text}");
    }

    [Theory]
    [InlineData("")]
    [InlineData("Sık sık buraya geliyorum, hiç sıkıntı yok")]
    [InlineData("Çantayı eve götürdüm, götürmek zorundaydım")]
    [InlineData("Nijer ve Niger'de gün batımı")]
    [InlineData("Sikke koleksiyonum")]
    [InlineData("Amasya'da akşam, amacım yürümek")]
    [InlineData("I got a new camera in 2024")]
    [InlineData("#sokaktan #gunbatimi #istanbul")]
    [InlineData("Scunthorpe ve Essex gezisi")]
    [InlineData("Picnic zamanı, pikachu")]
    [InlineData("Sıktı beni bu trafik, mkm arası yürüdüm")]
    [InlineData("Taşköprü ve Taşkent")]
    [InlineData("Fickle weather in Puttalam, Sri Lanka")]
    [InlineData("Привет из Москвы, хороший день")]
    [InlineData("Bonjour de Paris, très beau")]
    [InlineData("Bugün hava 0C, kullanıcı u80c9a1f")]
    public void Lets_normal_text_through(string text)
    {
        Assert.True(ContentFilter.IsClean(text), $"Yanlış alarm: {text} -> {ContentFilter.FindBlockedTerm(text)}");
    }
}

public class NsfwClassifierTests
{
    private static readonly string ModelPath = Path.Combine(AppContext.BaseDirectory, new MediaModerationOptions().ModelPath);

    [Fact]
    public void Model_ships_with_the_app_and_scores_normal_photo_as_safe()
    {
        // Model dosyası derleme çıktısına kopyalanmalı; yoksa sunucuda denetim sessizce kapalı kalır
        Assert.True(File.Exists(ModelPath), $"Model bulunamadı: {ModelPath}. Önce: powershell -File models/download-models.ps1");

        using var classifier = new NsfwClassifier(ModelPath);
        var score = classifier.NsfwProbability(TestMedia.Image(1080, 1350));

        Assert.NotNull(score);
        Assert.InRange(score!.Value, 0f, new MediaModerationOptions().ReviewThreshold);
    }

    [Fact]
    public void Undecodable_file_is_skipped()
    {
        using var classifier = new NsfwClassifier(ModelPath);
        Assert.Null(classifier.NsfwProbability(new byte[] { 1, 2, 3, 4 }));
    }
}

[Collection("api")]
public class ModerationTests
{
    private readonly ApiFactory _f;
    public ModerationTests(ApiFactory f) => _f = f;

    private void MakeModerator(TestUser user) =>
        _f.Services.GetRequiredService<IConfiguration>()["Moderation:AdminUserIds:0"] = user.Id.ToString();

    private static Task<HttpResponseMessage> Report(TestUser u, Guid postId, int reason = 1, string? note = null) =>
        u.Client.PostAsJsonAsync($"/api/Posts/{postId}/report", new { reason, note });

    [Fact]
    public async Task Profanity_in_comment_caption_and_tags_is_rejected_with_code()
    {
        var owner = await _f.CreateUserAsync();
        var postId = await owner.CreateImagePostAsync();

        var comment = await owner.Client.PostAsJsonAsync($"/api/posts/{postId}/comments", new { content = "s1kt1r git" });
        Assert.Equal(HttpStatusCode.BadRequest, comment.StatusCode);
        Assert.Equal(ContentFilter.ErrorCode, (await comment.Json()).GetProperty("Code").GetString());

        var caption = await owner.Client.PostAsync("/api/Posts",
            Helpers.PostForm(TestMedia.Image(1080, 1350), "a.jpg", "image/jpeg", description: "Bu ne amk"));
        Assert.Equal(HttpStatusCode.BadRequest, caption.StatusCode);

        var tags = await owner.Client.PostAsync("/api/Posts",
            Helpers.PostForm(TestMedia.Image(1080, 1350), "a.jpg", "image/jpeg", description: "Güzel bir gün", tags: new[] { "fuckyou" }));
        Assert.Equal(HttpStatusCode.BadRequest, tags.StatusCode);

        var edit = await owner.Client.PutAsJsonAsync($"/api/Posts/{postId}", new { description = "orospu" });
        Assert.Equal(HttpStatusCode.BadRequest, edit.StatusCode);

        // Normal metin geçer
        var ok = await owner.Client.PostAsJsonAsync($"/api/posts/{postId}/comments", new { content = "Sık sık buraya gelirim, sıkıntı yok" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
    }

    [Fact]
    public async Task Profanity_in_profile_is_rejected()
    {
        var u = await _f.CreateUserAsync();
        var bio = await u.Client.PutAsJsonAsync("/api/users/profile", new { bio = "amına koyim" });
        Assert.Equal(HttpStatusCode.BadRequest, bio.StatusCode);
    }

    [Fact]
    public async Task Cannot_report_own_or_missing_post_and_repeat_report_is_harmless()
    {
        var owner = await _f.CreateUserAsync();
        var other = await _f.CreateUserAsync();
        var postId = await owner.CreateImagePostAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await Report(owner, postId)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Report(other, Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _f.CreateClient().PostAsJsonAsync($"/api/Posts/{postId}/report", new { reason = 0 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Report(other, postId, reason: 99)).StatusCode);

        // Aynı kişi 3 kez şikayet etse de tek şikayet sayılır: gönderi gizlenmez
        for (var i = 0; i < 3; i++) Assert.Equal(HttpStatusCode.OK, (await Report(other, postId)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.Client.GetAsync($"/api/Posts/{postId}")).StatusCode);

        // Şikayet eden kişinin akışından düşer, sahibi ve diğerleri görmeye devam eder
        var reporterFeed = (await (await other.Client.GetAsync($"/api/Posts?userId={owner.Id}")).Json()).GetProperty("value");
        Assert.Empty(reporterFeed.GetProperty("items").EnumerateArray());
        var ownerFeed = (await (await owner.Client.GetAsync($"/api/Posts?userId={owner.Id}")).Json()).GetProperty("value");
        Assert.Single(ownerFeed.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task Post_is_hidden_after_enough_reports_and_moderator_can_restore_or_remove()
    {
        var owner = await _f.CreateUserAsync();
        var reporters = new List<TestUser>();
        for (var i = 0; i < 3; i++) reporters.Add(await _f.CreateUserAsync());
        var moderator = await _f.CreateUserAsync();
        var postId = await owner.CreateImagePostAsync(tags: new[] { "moderasyontest" });

        await Report(reporters[0], postId, reason: 1, note: "çıplaklık var");
        await Report(reporters[1], postId, reason: 2);
        Assert.Equal(HttpStatusCode.OK, (await owner.Client.GetAsync($"/api/Posts/{postId}")).StatusCode);

        await Report(reporters[2], postId, reason: 1);
        // Gizlendi: tekil sayfada, akışta, etiket akışında görünmez ve puan alamaz
        Assert.Equal(HttpStatusCode.NotFound, (await owner.Client.GetAsync($"/api/Posts/{postId}")).StatusCode);
        var feed = (await (await owner.Client.GetAsync($"/api/Posts?userId={owner.Id}")).Json()).GetProperty("value");
        Assert.DoesNotContain(feed.GetProperty("items").EnumerateArray(), i => i.GetProperty("id").GetGuid() == postId);
        var tagFeed = (await (await owner.Client.GetAsync("/api/Posts?tag=moderasyontest")).Json()).GetProperty("value");
        Assert.Empty(tagFeed.GetProperty("items").EnumerateArray());
        var rate = await reporters[0].Client.PostAsJsonAsync("/api/ratings", new { postId, score = 3 });
        Assert.False(rate.IsSuccessStatusCode);

        // Moderatör olmayan inceleme listesini göremez
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.Client.GetAsync("/api/moderation/reports")).StatusCode);

        MakeModerator(moderator);
        var queue = await (await moderator.Client.GetAsync("/api/moderation/reports")).Json();
        var entry = queue.EnumerateArray().Single(e => e.GetProperty("postId").GetGuid() == postId);
        Assert.Equal(3, entry.GetProperty("reportCount").GetInt32());
        Assert.True(entry.GetProperty("isHidden").GetBoolean());
        Assert.Equal((int)ReportReason.Nudity, entry.GetProperty("reasons")[0].GetProperty("reason").GetInt32());
        Assert.Equal("çıplaklık var", entry.GetProperty("notes")[0].GetString());

        // Uygun bulundu: geri açılır, listeden düşer, etiket akışına döner
        var keep = await moderator.Client.PostAsJsonAsync($"/api/moderation/posts/{postId}/resolve", new { decision = 0 });
        Assert.Equal(HttpStatusCode.OK, keep.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.Client.GetAsync($"/api/Posts/{postId}")).StatusCode);
        var tagFeedAfter = (await (await owner.Client.GetAsync("/api/Posts?tag=moderasyontest")).Json()).GetProperty("value");
        Assert.Single(tagFeedAfter.GetProperty("items").EnumerateArray());
        var queueAfter = await (await moderator.Client.GetAsync("/api/moderation/reports")).Json();
        Assert.DoesNotContain(queueAfter.EnumerateArray(), e => e.GetProperty("postId").GetGuid() == postId);

        // Yeni bir şikayet sıfırdan sayılır; moderatör kaldırırsa gönderi silinir
        var fresh = await _f.CreateUserAsync();
        await Report(fresh, postId, reason: 0);
        Assert.Equal(HttpStatusCode.OK, (await owner.Client.GetAsync($"/api/Posts/{postId}")).StatusCode);
        var remove = await moderator.Client.PostAsJsonAsync($"/api/moderation/posts/{postId}/resolve", new { decision = 1 });
        Assert.Equal(HttpStatusCode.OK, remove.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.Client.GetAsync($"/api/Posts/{postId}")).StatusCode);
    }

    private sealed class BlockEverything : IMediaModerator
    {
        public Task<MediaModerationResult> CheckAsync(PostMedia media, CancellationToken cancellationToken = default) =>
            Task.FromResult(MediaModerationResult.Block("test"));
    }

    private sealed class UnsureAboutEverything : IMediaModerator
    {
        public Task<MediaModerationResult> CheckAsync(PostMedia media, CancellationToken cancellationToken = default) =>
            Task.FromResult(MediaModerationResult.Review("porn=0.60"));
    }

    [Fact]
    public async Task Upload_the_model_is_unsure_about_is_published_and_queued_for_review()
    {
        var user = await _f.CreateUserAsync();
        var moderator = await _f.CreateUserAsync();
        using var unsure = _f.WithWebHostBuilder(b =>
            b.ConfigureTestServices(s => s.AddSingleton<IMediaModerator, UnsureAboutEverything>()));
        var client = unsure.CreateClient();
        client.DefaultRequestHeaders.Authorization = user.Client.DefaultRequestHeaders.Authorization;

        var res = await client.PostAsync("/api/Posts", Helpers.PostForm(TestMedia.Image(1080, 1350), "a.jpg", "image/jpeg"));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var postId = (await res.Json()).GetProperty("postId").GetGuid();

        // Yayında kalır (tek otomatik şikayet gizlemeye yetmez) ama moderatör kuyruğunda görünür
        Assert.Equal(HttpStatusCode.OK, (await user.Client.GetAsync($"/api/Posts/{postId}")).StatusCode);
        MakeModerator(moderator);
        var queue = await (await moderator.Client.GetAsync("/api/moderation/reports")).Json();
        var entry = queue.EnumerateArray().Single(e => e.GetProperty("postId").GetGuid() == postId);
        Assert.Equal(1, entry.GetProperty("reportCount").GetInt32());
        Assert.False(entry.GetProperty("isHidden").GetBoolean());
        Assert.Contains("Otomatik denetim", entry.GetProperty("notes")[0].GetString());
    }

    [Fact]
    public async Task Upload_rejected_by_media_moderator_is_not_published()
    {
        var user = await _f.CreateUserAsync();
        using var blocking = _f.WithWebHostBuilder(b =>
            b.ConfigureTestServices(s => s.AddSingleton<IMediaModerator, BlockEverything>()));
        var client = blocking.CreateClient();
        client.DefaultRequestHeaders.Authorization = user.Client.DefaultRequestHeaders.Authorization;

        var res = await client.PostAsync("/api/Posts", Helpers.PostForm(TestMedia.Image(1080, 1350), "a.jpg", "image/jpeg"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.Equal(MediaModerationResult.ErrorCode, (await res.Json()).GetProperty("code").GetString());

        var mine = (await (await user.Client.GetAsync($"/api/Posts?userId={user.Id}")).Json()).GetProperty("value");
        Assert.Empty(mine.GetProperty("items").EnumerateArray());
    }
}
