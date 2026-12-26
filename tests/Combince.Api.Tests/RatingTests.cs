using System.Net;
using System.Net.Http.Json;

namespace Combince.Api.Tests;

[Collection("api")]
public class RatingTests
{
    private readonly ApiFactory _f;
    public RatingTests(ApiFactory f) => _f = f;

    [Theory]
    [InlineData(0.5)]
    [InlineData(10.5)]
    [InlineData(7.3)]
    [InlineData(0)]
    public async Task Invalid_scores_are_rejected(double score)
    {
        var owner = await _f.CreateUserAsync();
        var voter = await _f.CreateUserAsync();
        var postId = await owner.CreateImagePostAsync();
        var res = await voter.Client.PostAsJsonAsync("/api/ratings", new { postId, score });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Cannot_rate_own_post()
    {
        var owner = await _f.CreateUserAsync();
        var postId = await owner.CreateImagePostAsync();
        var res = await owner.Client.PostAsJsonAsync("/api/ratings", new { postId, score = 10 });
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task Cannot_rate_missing_post_and_requires_login()
    {
        var voter = await _f.CreateUserAsync();
        var missing = await voter.Client.PostAsJsonAsync("/api/ratings", new { postId = Guid.NewGuid(), score = 5 });
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        var anon = await _f.CreateClient().PostAsJsonAsync("/api/ratings", new { postId = Guid.NewGuid(), score = 5 });
        Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);
    }

    [Fact]
    public async Task Rating_updates_average_one_vote_per_user_and_can_be_withdrawn()
    {
        var owner = await _f.CreateUserAsync();
        var a = await _f.CreateUserAsync();
        var b = await _f.CreateUserAsync();
        var postId = await owner.CreateImagePostAsync();

        var r1 = await (await a.Client.PostAsJsonAsync("/api/ratings", new { postId, score = 8 })).Json();
        Assert.Equal(8, r1.GetProperty("averageRating").GetDouble());
        Assert.Equal(1, r1.GetProperty("totalVotes").GetInt32());

        var r2 = await (await b.Client.PostAsJsonAsync("/api/ratings", new { postId, score = 5.5 })).Json();
        Assert.Equal(6.8, r2.GetProperty("averageRating").GetDouble()); // (8+5.5)/2 = 6.75 -> 6.8
        Assert.Equal(2, r2.GetProperty("totalVotes").GetInt32());

        // Aynı kullanıcı tekrar puan verirse oy sayısı artmaz, puan güncellenir
        var r3 = await (await a.Client.PostAsJsonAsync("/api/ratings", new { postId, score = 10 })).Json();
        Assert.Equal(2, r3.GetProperty("totalVotes").GetInt32());
        Assert.Equal(7.8, r3.GetProperty("averageRating").GetDouble()); // (10+5.5)/2 = 7.75 -> 7.8

        // Özet: dağılım + benim puanım
        var summary = await (await a.Client.GetAsync($"/api/ratings/{postId}/summary")).Json();
        Assert.Equal(10, summary.GetProperty("myScore").GetDouble());
        var dist = summary.GetProperty("distribution").EnumerateArray().Select(x => x.GetInt32()).ToArray();
        Assert.Equal(10, dist.Length);
        Assert.Equal(1, dist[4]);  // 5.5 -> 5 kovası
        Assert.Equal(1, dist[9]);  // 10 kovası

        // Feed'deki post özeti olayla güncellenir
        await Helpers.Eventually(async () => (await a.Client.GetPostAsync(postId)).GetProperty("averageRating").GetDouble() == 7.8);
        Assert.Equal(10, (await a.Client.GetPostAsync(postId)).GetProperty("myRating").GetDouble());

        // Oyu geri çek -> tekrar oy verebilmeli (unique index çakışmamalı)
        var del = await (await a.Client.DeleteAsync($"/api/ratings/{postId}")).Json();
        Assert.Equal(1, del.GetProperty("totalVotes").GetInt32());
        Assert.Equal(5.5, del.GetProperty("averageRating").GetDouble());
        var again = await a.Client.PostAsJsonAsync("/api/ratings", new { postId, score = 9 });
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(2, (await again.Json()).GetProperty("totalVotes").GetInt32());
    }

    [Fact]
    public async Task Rating_deleted_post_fails()
    {
        var owner = await _f.CreateUserAsync();
        var voter = await _f.CreateUserAsync();
        var postId = await owner.CreateImagePostAsync();
        Assert.Equal(HttpStatusCode.OK, (await owner.Client.DeleteAsync($"/api/Posts/{postId}")).StatusCode);
        var res = await voter.Client.PostAsJsonAsync("/api/ratings", new { postId, score = 7 });
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }
}
