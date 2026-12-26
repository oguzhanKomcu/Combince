using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Combince.Api.Tests;

/// <summary>
/// Sıralama kuralları: dönem penceresi (Türkiye saati), en az oy şartı, Bayes ortalaması
/// (tek bir 10, çok oylu yüksek ortalamayı geçemez), izleyiciye özel alanlar.
/// Veritabanı testler arasında ortak olduğu için sadece kendi gönderilerimizin göreli sırasına bakılır;
/// sıra 60 sn önbelleklendiği için bu test kendine özgü bir limit (ayrı önbellek anahtarı) kullanır.
/// </summary>
[Collection("api")]
public class LeaderboardTests
{
    private readonly ApiFactory _f;
    public LeaderboardTests(ApiFactory f) => _f = f;

    [Fact]
    public async Task Ranks_by_weighted_average_and_requires_min_votes()
    {
        var author = await _f.CreateUserAsync();
        var raters = new List<TestUser>();
        for (int i = 0; i < 4; i++) raters.Add(await _f.CreateUserAsync());

        var strong = await author.CreateImagePostAsync();   // 4 oy, ortalama 9
        var lucky = await author.CreateImagePostAsync();    // 2 oy, ortalama 10 -> az oylu, ortalamaya çekilir
        var single = await author.CreateImagePostAsync();   // 1 oy -> listeye girmez
        var weak = await author.CreateImagePostAsync();     // 3 oy, ortalama 4

        foreach (var r in raters) await Rate(r, strong, 9);
        await Rate(raters[0], lucky, 10);
        await Rate(raters[1], lucky, 10);
        await Rate(raters[0], single, 10);
        for (int i = 0; i < 3; i++) await Rate(raters[i], weak, 4);

        // Ortalamalar olayla posta yansır
        await Helpers.Eventually(async () => (await author.Client.GetPostAsync(weak)).GetProperty("totalVotes").GetInt32() == 3);
        await Helpers.Eventually(async () => (await author.Client.GetPostAsync(strong)).GetProperty("totalVotes").GetInt32() == 4);

        var board = await (await raters[0].Client.GetAsync("/api/Posts/leaderboard?period=0&limit=47")).Json();
        var ids = board.GetProperty("entries").EnumerateArray()
            .Select(e => e.GetProperty("post").GetProperty("id").GetGuid()).ToList();

        Assert.Contains(strong, ids);
        Assert.Contains(lucky, ids);
        Assert.Contains(weak, ids);
        Assert.DoesNotContain(single, ids); // MinVotes = 2
        Assert.True(ids.IndexOf(strong) < ids.IndexOf(lucky), "4 oyla 9, 2 oyla 10'un önünde olmalı");
        Assert.True(ids.IndexOf(lucky) < ids.IndexOf(weak));

        // Sıra numaraları 1'den başlar, boşluksuz artar
        var ranks = board.GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("rank").GetInt32()).ToList();
        Assert.Equal(Enumerable.Range(1, ranks.Count), ranks);

        // İzleyiciye özel: rater0'ın kendi puanı görünür
        var mine = board.GetProperty("entries").EnumerateArray()
            .First(e => e.GetProperty("post").GetProperty("id").GetGuid() == strong);
        Assert.Equal(9, mine.GetProperty("post").GetProperty("myRating").GetDouble());
        Assert.Equal(2, board.GetProperty("minVotes").GetInt32());
    }

    [Fact]
    public async Task Periods_follow_turkey_calendar()
    {
        var u = await _f.CreateUserAsync();
        foreach (var (period, minDays, maxDays) in new[] { (0, 1, 1), (1, 7, 7), (2, 28, 31) })
        {
            var b = await (await u.Client.GetAsync($"/api/Posts/leaderboard?period={period}")).Json();
            var start = b.GetProperty("periodStart").GetDateTime();
            var end = b.GetProperty("resetsAt").GetDateTime();
            var days = (end - start).TotalDays;
            Assert.InRange(days, minDays, maxDays);
            // Türkiye gece yarısı = 21:00 UTC
            Assert.Equal(21, start.Hour);
            Assert.True(start <= DateTime.UtcNow && DateTime.UtcNow < end);
        }
        // Haftalık dönem Pazartesi başlar (UTC'de Pazar 21:00)
        var week = await (await u.Client.GetAsync("/api/Posts/leaderboard?period=1")).Json();
        Assert.Equal(DayOfWeek.Sunday, week.GetProperty("periodStart").GetDateTime().DayOfWeek);

        Assert.Equal(HttpStatusCode.OK, (await u.Client.GetAsync("/api/Posts/leaderboard?limit=5000")).StatusCode);
    }

    private static async Task Rate(TestUser u, Guid postId, double score)
    {
        var res = await u.Client.PostAsJsonAsync("/api/ratings", new { postId, score });
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
    }
}
