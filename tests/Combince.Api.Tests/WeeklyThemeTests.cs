using System.Net.Http.Json;
using Combince.Modules.Posts.Core.Features.Themes;
using Microsoft.Extensions.DependencyInjection;

namespace Combince.Api.Tests;

/// <summary>
/// Haftalık tema: hafta sınırları, katılım (etiket + hafta içinde paylaşım), sıralama kuralı,
/// kazanan seçimi (rozet) ve kapatmanın idempotent/yarışa dayanıklı olması.
/// Veritabanı testler arasında ortak; bu sınıf kendi gönderilerinin göreli durumuna bakar.
/// </summary>
[Collection("api")]
public class WeeklyThemeTests
{
    private readonly ApiFactory _f;
    public WeeklyThemeTests(ApiFactory f) => _f = f;

    [Fact]
    public async Task Current_theme_spans_turkey_week_and_rotates_from_catalog()
    {
        var u = await _f.CreateUserAsync();
        var theme = await (await u.Client.GetAsync("/api/Posts/themes/current")).Json();

        var start = theme.GetProperty("weekStart").GetDateTime();
        var end = theme.GetProperty("endsAt").GetDateTime();
        Assert.Equal(7, (end - start).TotalDays);
        Assert.Equal(DayOfWeek.Sunday, start.DayOfWeek); // Pazartesi 00:00 Türkiye = Pazar 21:00 UTC
        Assert.Equal(21, start.Hour);
        Assert.True(start <= DateTime.UtcNow && DateTime.UtcNow < end);

        var tag = theme.GetProperty("tag").GetString();
        Assert.Contains(WeeklyThemeCatalog.Themes, t => t.Tag == tag && t.Key == theme.GetProperty("key").GetString());
        // Art arda haftalar farklı tema
        Assert.NotEqual(WeeklyThemeCatalog.ForWeekStart(start).Tag, WeeklyThemeCatalog.ForWeekStart(start.AddDays(7)).Tag);

        // Geçen hafta her zaman kapanmış olarak gelir (kazanan olmasa da)
        var last = theme.GetProperty("lastWeek");
        Assert.Equal(start.AddDays(-7), last.GetProperty("weekStart").GetDateTime());
    }

    [Fact]
    public async Task Tagged_posts_compete_and_finalizing_awards_one_badge()
    {
        var anon = await _f.CreateUserAsync();
        var tag = (await (await anon.Client.GetAsync("/api/Posts/themes/current")).Json()).GetProperty("tag").GetString()!;

        var author = await _f.CreateUserAsync();
        var rival = await _f.CreateUserAsync();
        var raters = new List<TestUser>();
        for (int i = 0; i < 4; i++) raters.Add(await _f.CreateUserAsync());

        var best = await author.CreateImagePostAsync(tags: new[] { tag });      // 4 oy, 9
        var second = await rival.CreateImagePostAsync(tags: new[] { "#" + tag }); // 3 oy, 7
        var untagged = await author.CreateImagePostAsync(tags: new[] { "baska" }); // temaya katılmaz

        foreach (var r in raters) await Rate(r, best, 9);
        for (int i = 0; i < 3; i++) await Rate(raters[i], second, 7);
        foreach (var r in raters) await Rate(r, untagged, 10);
        await Helpers.Eventually(async () => (await author.Client.GetPostAsync(best)).GetProperty("totalVotes").GetInt32() == 4);
        await Helpers.Eventually(async () => (await rival.Client.GetPostAsync(second)).GetProperty("totalVotes").GetInt32() == 3);
        await Helpers.Eventually(async () => (await author.Client.GetPostAsync(untagged)).GetProperty("totalVotes").GetInt32() == 4);

        // Sıralama 60 sn önbellekli; aynı test DB'sinde ilk istek bu testin oy vermesinden önce gelmiş olabilir,
        // bu yüzden doğrudan kapatma kuralını (aynı sıralama fonksiyonu) çağırıp sonucu kontrol ediyoruz.
        var theme = await (await author.Client.GetAsync("/api/Posts/themes/current")).Json();
        Assert.Equal(1, theme.GetProperty("myEntryCount").GetInt32()); // "baska" etiketli gönderi sayılmaz
        var weekStart = theme.GetProperty("weekStart").GetDateTime().ToUniversalTime();

        using (var scope = _f.Services.CreateScope())
        {
            var finalizer = scope.ServiceProvider.GetRequiredService<WeeklyThemeFinalizer>();
            var result = await finalizer.FinalizeAsync(weekStart, CancellationToken.None);
            Assert.Equal(best, result.WinnerPostId);
            Assert.Equal(tag, result.Tag);
            Assert.True(result.EntryCount >= 2);

            // İdempotent: ikinci kapatma aynı sonucu döner, yeni rozet vermez
            var again = await finalizer.FinalizeAsync(weekStart, CancellationToken.None);
            Assert.Equal(result.DecidedAt, again.DecidedAt);
        }

        var badges = await (await anon.Client.GetAsync($"/api/Posts/themes/badges/{author.Id}")).Json();
        var list = badges.EnumerateArray().ToList();
        Assert.Single(list);
        Assert.Equal(best, list[0].GetProperty("winnerPostId").GetGuid());
        Assert.Equal(tag, list[0].GetProperty("tag").GetString());
        Assert.Equal(4, list[0].GetProperty("winnerVotes").GetInt32());
        Assert.False(string.IsNullOrEmpty(list[0].GetProperty("winnerThumbnailUrl").GetString()));
        Assert.Equal(author.Username, list[0].GetProperty("winnerUsername").GetString());

        var rivalBadges = await (await anon.Client.GetAsync($"/api/Posts/themes/badges/{rival.Id}")).Json();
        Assert.Empty(rivalBadges.EnumerateArray());
    }

    [Fact]
    public async Task Concurrent_finalize_writes_a_single_result()
    {
        // Gönderisi olmayan eski bir hafta: kazanan yok ama hafta kapanır
        var week = new DateTime(2025, 3, 2, 21, 0, 0, DateTimeKind.Utc);
        var tasks = Enumerable.Range(0, 4).Select(async _ =>
        {
            using var scope = _f.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<WeeklyThemeFinalizer>().FinalizeAsync(week, CancellationToken.None);
        }).ToList();
        var results = await Task.WhenAll(tasks);

        Assert.All(results, r => Assert.Null(r.WinnerPostId));
        Assert.Single(results.Select(r => r.DecidedAt).Distinct());
    }

    private static async Task Rate(TestUser u, Guid postId, double score)
    {
        var res = await u.Client.PostAsJsonAsync("/api/ratings", new { postId, score });
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
    }
    [Fact]
    public async Task Theme_entries_list_includes_unrated_posts_newest_first()
    {
        var u = await _f.CreateUserAsync();
        var theme = await (await u.Client.GetAsync("/api/Posts/themes/current")).Json();
        var tag = theme.GetProperty("tag").GetString()!;
        var since = theme.GetProperty("weekStart").GetDateTime();

        var first = await u.CreateImagePostAsync(tags: new[] { tag });
        var second = await u.CreateImagePostAsync(tags: new[] { tag });
        var other = await u.CreateImagePostAsync(tags: new[] { "baska" });

        var url = $"/api/Posts?tag={Uri.EscapeDataString(tag)}&since={Uri.EscapeDataString(since.ToString("o"))}&pageSize=50";
        var items = (await (await u.Client.GetAsync(url)).Json()).GetProperty("value").GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetGuid()).ToList();

        Assert.Contains(first, items);
        Assert.Contains(second, items);
        Assert.DoesNotContain(other, items);
        Assert.True(items.IndexOf(second) < items.IndexOf(first)); // en yeni önce

        // Haftadan sonraki bir başlangıç verilirse bu gönderiler gelmez
        var future = $"/api/Posts?tag={Uri.EscapeDataString(tag)}&since={Uri.EscapeDataString(DateTime.UtcNow.AddMinutes(5).ToString("o"))}";
        var none = (await (await u.Client.GetAsync(future)).Json()).GetProperty("value").GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetGuid());
        Assert.DoesNotContain(first, none);
    }
}
