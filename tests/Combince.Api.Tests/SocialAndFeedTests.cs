using System.Net;
using System.Net.Http.Json;

namespace Combince.Api.Tests;

[Collection("api")]
public class SocialAndFeedTests
{
    private readonly ApiFactory _f;
    public SocialAndFeedTests(ApiFactory f) => _f = f;

    [Fact]
    public async Task Follow_rules_self_idempotent_and_spoof_proof()
    {
        var a = await _f.CreateUserAsync();
        var b = await _f.CreateUserAsync();
        var c = await _f.CreateUserAsync();

        var self = await a.Client.PostAsJsonAsync("/api/social/follows", new { followingId = a.Id });
        Assert.Equal(HttpStatusCode.BadRequest, self.StatusCode);

        // Kullanıcı replikası olayla oluşur; hazır olana kadar dene
        await Helpers.Eventually(async () => (await a.Client.PostAsJsonAsync("/api/social/follows", new { followingId = b.Id })).IsSuccessStatusCode);
        var again = await a.Client.PostAsJsonAsync("/api/social/follows", new { followingId = b.Id });
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);

        // c, a'nın adına takip etmeye çalışıyor -> c'nin kendi adına yapılır
        await Helpers.Eventually(async () => (await c.Client.PostAsJsonAsync("/api/social/follows", new { followerId = a.Id, followingId = b.Id })).IsSuccessStatusCode);
        var followers = await (await a.Client.GetAsync($"/api/social/follows/{b.Id}/followers?pageSize=50")).Json();
        Assert.Contains(c.Id.ToString(), followers.ToString());

        Assert.Equal(HttpStatusCode.OK, (await a.Client.DeleteAsync($"/api/social/follows/{b.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.Client.DeleteAsync($"/api/social/follows/{b.Id}")).StatusCode); // idempotent

        var missing = await a.Client.PostAsJsonAsync("/api/social/follows", new { followingId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        var anon = await _f.CreateClient().PostAsJsonAsync("/api/social/follows", new { followingId = b.Id });
        Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);
    }

    [Fact]
    public async Task Save_rules_and_feed_enrichment()
    {
        var owner = await _f.CreateUserAsync();
        var viewer = await _f.CreateUserAsync();
        var postId = await owner.CreateImagePostAsync(audience: 2);

        Assert.Equal(HttpStatusCode.NotFound, (await viewer.Client.PostAsync($"/api/social/saved-posts/{Guid.NewGuid()}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.Client.PostAsync($"/api/social/saved-posts/{postId}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.Client.PostAsync($"/api/social/saved-posts/{postId}", null)).StatusCode); // idempotent

        var post = await viewer.Client.GetPostAsync(postId);
        Assert.True(post.GetProperty("isSaved").GetBoolean());
        Assert.False(post.GetProperty("isOwner").GetBoolean());
        Assert.Equal(owner.Username, post.GetProperty("username").GetString());
        Assert.Equal(2, post.GetProperty("audience").GetInt32());
        Assert.True(post.GetProperty("width").GetInt32() > 0);

        Assert.True((await owner.Client.GetPostAsync(postId)).GetProperty("isOwner").GetBoolean());

        Assert.Equal(HttpStatusCode.OK, (await viewer.Client.DeleteAsync($"/api/social/saved-posts/{postId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.Client.DeleteAsync($"/api/social/saved-posts/{postId}")).StatusCode);
        Assert.False((await viewer.Client.GetPostAsync(postId)).GetProperty("isSaved").GetBoolean());
    }

    [Fact]
    public async Task Feed_filters_by_audience_and_author_and_caps_page_size()
    {
        var u = await _f.CreateUserAsync();
        var women = await u.CreateImagePostAsync(audience: 1);
        var men = await u.CreateImagePostAsync(audience: 2);
        var unisex = await u.CreateImagePostAsync(audience: 0);

        var womenFeed = (await (await u.Client.GetAsync($"/api/Posts?audience=1&userId={u.Id}")).Json()).GetProperty("value");
        var ids = womenFeed.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();
        Assert.Contains(women, ids);
        Assert.Contains(unisex, ids);   // unisex herkese görünür
        Assert.DoesNotContain(men, ids);

        var mine = (await (await u.Client.GetAsync($"/api/Posts?userId={u.Id}")).Json()).GetProperty("value");
        Assert.Equal(3, mine.GetProperty("totalCount").GetInt32());
        Assert.Equal(unisex, mine.GetProperty("items")[0].GetProperty("id").GetGuid()); // en yeni önce

        var capped = (await (await u.Client.GetAsync("/api/Posts?pageSize=500")).Json()).GetProperty("value");
        Assert.Equal(50, capped.GetProperty("pageSize").GetInt32());

        // Anonim kullanıcı da feed'i görebilir (benim puanım/kaydettim alanları boş)
        var anon = await _f.CreateClient().GetAsync("/api/Posts");
        Assert.Equal(HttpStatusCode.OK, anon.StatusCode);
    }

    [Fact]
    public async Task Post_update_and_delete_only_by_owner()
    {
        var owner = await _f.CreateUserAsync();
        var other = await _f.CreateUserAsync();
        var postId = await owner.CreateImagePostAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await other.Client.PutAsJsonAsync($"/api/Posts/{postId}", new { description = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.Client.DeleteAsync($"/api/Posts/{postId}")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await owner.Client.PutAsJsonAsync($"/api/Posts/{postId}", new { description = "yeni", tags = new[] { "Yaz" }, audience = 1 })).StatusCode);
        var p = await owner.Client.GetPostAsync(postId);
        Assert.Equal("yeni", p.GetProperty("description").GetString());
        Assert.Equal("yaz", p.GetProperty("tags")[0].GetString());
        Assert.Equal(1, p.GetProperty("audience").GetInt32());

        Assert.Equal(HttpStatusCode.OK, (await owner.Client.DeleteAsync($"/api/Posts/{postId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.Client.GetAsync($"/api/Posts/{postId}")).StatusCode);
    }

    [Fact]
    public async Task Feed_response_is_compressed()
    {
        var handler = _f.Server.CreateHandler();
        var client = new HttpClient(handler) { BaseAddress = _f.Server.BaseAddress };
        var req = new HttpRequestMessage(HttpMethod.Get, "/api/Posts?pageSize=50");
        req.Headers.AcceptEncoding.ParseAdd("br");
        var res = await client.SendAsync(req);
        Assert.Contains("br", res.Content.Headers.ContentEncoding);
    }
}
