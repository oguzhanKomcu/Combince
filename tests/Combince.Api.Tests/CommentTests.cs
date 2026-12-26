using System.Net;
using System.Net.Http.Json;

namespace Combince.Api.Tests;

[Collection("api")]
public class CommentTests
{
    private readonly ApiFactory _f;
    public CommentTests(ApiFactory f) => _f = f;

    private static async Task<Guid> Comment(TestUser u, Guid postId, string content, Guid? parent = null)
    {
        var res = await u.Client.PostAsJsonAsync($"/api/posts/{postId}/comments", new { content, parentCommentId = parent });
        var json = await res.Json();
        Assert.True(res.IsSuccessStatusCode, json.ToString());
        return json.GetProperty("commentId").GetGuid();
    }

    [Fact]
    public async Task Content_rules_empty_whitespace_and_too_long()
    {
        var owner = await _f.CreateUserAsync();
        var postId = await owner.CreateImagePostAsync();
        foreach (var bad in new[] { "", "    ", new string('a', 501) })
        {
            var res = await owner.Client.PostAsJsonAsync($"/api/posts/{postId}/comments", new { content = bad });
            Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        }
        // 500 karakter sınırda kabul edilir, baştaki/sondaki boşluklar kırpılır
        var id = await Comment(owner, postId, "  " + new string('a', 500) + "  ");
        var list = await (await owner.Client.GetAsync($"/api/posts/{postId}/comments")).Json();
        Assert.Equal(500, list.GetProperty("value")[0].GetProperty("content").GetString()!.Length);
    }

    [Fact]
    public async Task Cannot_comment_on_missing_post_or_anonymously()
    {
        var u = await _f.CreateUserAsync();
        var missing = await u.Client.PostAsJsonAsync($"/api/posts/{Guid.NewGuid()}/comments", new { content = "hey" });
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        var postId = await u.CreateImagePostAsync();
        var anon = await _f.CreateClient().PostAsJsonAsync($"/api/posts/{postId}/comments", new { content = "hey" });
        Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);
    }

    [Fact]
    public async Task Spoofed_userId_in_body_is_ignored()
    {
        var owner = await _f.CreateUserAsync();
        var victim = await _f.CreateUserAsync();
        var attacker = await _f.CreateUserAsync();
        var postId = await owner.CreateImagePostAsync();

        var res = await attacker.Client.PostAsJsonAsync($"/api/posts/{postId}/comments", new { content = "kimim ben?", userId = victim.Id });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var list = await (await owner.Client.GetAsync($"/api/posts/{postId}/comments")).Json();
        Assert.Equal(attacker.Id, list.GetProperty("value")[0].GetProperty("userId").GetGuid());
        Assert.Equal(attacker.Username, list.GetProperty("value")[0].GetProperty("username").GetString());
    }

    [Fact]
    public async Task Replies_are_single_level_and_counted()
    {
        var owner = await _f.CreateUserAsync();
        var other = await _f.CreateUserAsync();
        var postId = await owner.CreateImagePostAsync();

        var root = await Comment(owner, postId, "ana yorum");
        var reply = await Comment(other, postId, "yanıt", root);
        var replyToReply = await Comment(owner, postId, "yanıta yanıt", reply);

        var replies = await (await owner.Client.GetAsync($"/api/posts/{postId}/comments/{root}/replies")).Json();
        var items = replies.GetProperty("value").EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        Assert.All(items, i => Assert.Equal(root, i.GetProperty("parentCommentId").GetGuid()));
        Assert.Equal(reply, items[0].GetProperty("commentId").GetGuid()); // eskiden yeniye

        var top = await (await owner.Client.GetAsync($"/api/posts/{postId}/comments")).Json();
        Assert.Single(top.GetProperty("value").EnumerateArray());
        Assert.Equal(2, top.GetProperty("value")[0].GetProperty("replyCount").GetInt32());

        // Feed'deki yorum sayısı tüm aktif yorumları sayar
        Assert.Equal(3, (await owner.Client.GetPostAsync(postId)).GetProperty("commentsCount").GetInt32());

        // Başka posttaki yoruma yanıt verilemez
        var otherPost = await owner.CreateImagePostAsync();
        var cross = await other.Client.PostAsJsonAsync($"/api/posts/{otherPost}/comments", new { content = "x", parentCommentId = root });
        Assert.Equal(HttpStatusCode.NotFound, cross.StatusCode);
    }

    [Fact]
    public async Task Edit_only_by_author_and_marked_edited()
    {
        var owner = await _f.CreateUserAsync();
        var other = await _f.CreateUserAsync();
        var postId = await owner.CreateImagePostAsync();
        var id = await Comment(other, postId, "ilk hali");

        var forbidden = await owner.Client.PutAsJsonAsync($"/api/posts/{postId}/comments/{id}", new { newContent = "hack" });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        var empty = await other.Client.PutAsJsonAsync($"/api/posts/{postId}/comments/{id}", new { newContent = "  " });
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);

        var ok = await other.Client.PutAsJsonAsync($"/api/posts/{postId}/comments/{id}", new { newContent = "düzenlendi" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var c = (await (await other.Client.GetAsync($"/api/posts/{postId}/comments")).Json()).GetProperty("value")[0];
        Assert.Equal("düzenlendi", c.GetProperty("content").GetString());
        Assert.True(c.GetProperty("isEdited").GetBoolean());
        Assert.True(c.GetProperty("isMine").GetBoolean());
    }

    [Fact]
    public async Task Delete_by_author_or_post_owner_cascades_to_replies()
    {
        var owner = await _f.CreateUserAsync();
        var commenter = await _f.CreateUserAsync();
        var stranger = await _f.CreateUserAsync();
        var postId = await owner.CreateImagePostAsync();

        var c1 = await Comment(commenter, postId, "silinecek");
        await Comment(stranger, postId, "yanıt", c1);

        var notAllowed = await stranger.Client.DeleteAsync($"/api/posts/{postId}/comments/{c1}");
        Assert.Equal(HttpStatusCode.Forbidden, notAllowed.StatusCode);

        // Kombin sahibi kendi postundaki yorumu silebilir
        var byOwner = await owner.Client.DeleteAsync($"/api/posts/{postId}/comments/{c1}");
        Assert.Equal(HttpStatusCode.OK, byOwner.StatusCode);
        // Yorum sayacı olayla (asenkron) düşer: yorum + yanıtı = 2 -> 0
        await Helpers.Eventually(async () => (await owner.Client.GetPostAsync(postId)).GetProperty("commentsCount").GetInt32() == 0);

        var c2 = await Comment(commenter, postId, "kendim silerim");
        Assert.Equal(HttpStatusCode.OK, (await commenter.Client.DeleteAsync($"/api/posts/{postId}/comments/{c2}")).StatusCode);
    }

    [Fact]
    public async Task Likes_are_idempotent_and_reflected_per_viewer()
    {
        var owner = await _f.CreateUserAsync();
        var a = await _f.CreateUserAsync();
        var b = await _f.CreateUserAsync();
        var postId = await owner.CreateImagePostAsync();
        var id = await Comment(owner, postId, "beğen beni");

        var like1 = await (await a.Client.PostAsync($"/api/posts/{postId}/comments/{id}/likes", null)).Json();
        var like2 = await (await a.Client.PostAsync($"/api/posts/{postId}/comments/{id}/likes", null)).Json(); // çift dokunma
        Assert.Equal(1, like2.GetProperty("likeCount").GetInt32());
        await b.Client.PostAsync($"/api/posts/{postId}/comments/{id}/likes", null);

        // Listedeki sayaç olayla güncellenir (yanıttaki sayı ise anında doğru)
        await Helpers.Eventually(async () => (await (await a.Client.GetAsync($"/api/posts/{postId}/comments")).Json()).GetProperty("value")[0].GetProperty("likeCount").GetInt32() == 2);
        var asA = (await (await a.Client.GetAsync($"/api/posts/{postId}/comments")).Json()).GetProperty("value")[0];
        Assert.True(asA.GetProperty("isLikedByMe").GetBoolean());
        var asOwner = (await (await owner.Client.GetAsync($"/api/posts/{postId}/comments")).Json()).GetProperty("value")[0];
        Assert.False(asOwner.GetProperty("isLikedByMe").GetBoolean());

        var un1 = await (await a.Client.DeleteAsync($"/api/posts/{postId}/comments/{id}/likes")).Json();
        var un2 = await (await a.Client.DeleteAsync($"/api/posts/{postId}/comments/{id}/likes")).Json();
        Assert.Equal(1, un2.GetProperty("likeCount").GetInt32());
        Assert.False(un2.GetProperty("isLiked").GetBoolean());

        // Tekrar beğenme (soft-delete edilmiş kaydı yeniden aktifleştirir)
        var relike = await (await a.Client.PostAsync($"/api/posts/{postId}/comments/{id}/likes", null)).Json();
        Assert.Equal(2, relike.GetProperty("likeCount").GetInt32());

        // Yorum başka posta aitse route uyuşmazlığı 404
        var otherPost = await owner.CreateImagePostAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await a.Client.PostAsync($"/api/posts/{otherPost}/comments/{id}/likes", null)).StatusCode);
    }
}
