using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Combince.Modules.Social.Core.Features.Follows.Commands.FollowUser;
using MassTransit;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Combince.Api.Tests;

/// <summary>
/// Olay tabanlı etkileşim altyapısının testleri: outbox teslimi, idempotent tüketiciler, atomik sayaçlar ve bildirimler.
/// Yan etkiler asenkron olduğu için kontroller Helpers.Eventually ile yapılır.
/// </summary>
[Collection("api")]
public class EventDrivenTests
{
    private readonly ApiFactory _f;
    public EventDrivenTests(ApiFactory f) => _f = f;

    // ── Sayaçlar ────────────────────────────────────────────────────────────

    [Fact]
    public async Task Comment_counter_follows_create_and_delete_events_including_replies()
    {
        var owner = await _f.CreateUserAsync();
        var a = await _f.CreateUserAsync();
        var postId = await owner.CreateImagePostAsync();

        var c1 = await Comment(a, postId, "ilk");
        await Comment(owner, postId, "yanıt", c1);
        await Comment(a, postId, "ikinci");
        await Helpers.Eventually(async () => await CommentsCount(owner, postId) == 3);

        // Üst yorum silinince yanıtı da gider: 3 -> 1
        Assert.Equal(HttpStatusCode.OK, (await a.Client.DeleteAsync($"/api/posts/{postId}/comments/{c1}")).StatusCode);
        await Helpers.Eventually(async () => await CommentsCount(owner, postId) == 1);
    }

    [Fact]
    public async Task Concurrent_comments_and_likes_are_all_counted()
    {
        var owner = await _f.CreateUserAsync();
        var postId = await owner.CreateImagePostAsync();
        var commentId = await Comment(owner, postId, "çok beğenilecek");

        var users = new List<TestUser>();
        for (int i = 0; i < 12; i++) users.Add(await _f.CreateUserAsync("c"));

        // 12 kullanıcı AYNI ANDA yorum yazar ve aynı yorumu beğenir
        await Task.WhenAll(users.Select(async u =>
        {
            var res = await u.Client.PostAsJsonAsync($"/api/posts/{postId}/comments", new { content = "harika" });
            Assert.True(res.IsSuccessStatusCode);
            var like = await u.Client.PostAsync($"/api/posts/{postId}/comments/{commentId}/likes", null);
            Assert.True(like.IsSuccessStatusCode);
        }));

        await Helpers.Eventually(async () => await CommentsCount(owner, postId) == 13);
        await Helpers.Eventually(async () => await LikeCount(owner, postId, commentId) == 12);
    }

    [Fact]
    public async Task Follow_counters_update_once_even_on_double_tap()
    {
        var a = await _f.CreateUserAsync();
        var b = await _f.CreateUserAsync();

        // Çift dokunma: iki eşzamanlı takip isteği
        var results = await Task.WhenAll(
            a.Client.PostAsJsonAsync("/api/social/follows", new { followingId = b.Id }),
            a.Client.PostAsJsonAsync("/api/social/follows", new { followingId = b.Id }));
        Assert.All(results, r => Assert.True(r.IsSuccessStatusCode, r.StatusCode.ToString()));

        await Helpers.Eventually(async () => (await Profile(a, b.Id)).GetProperty("followersCount").GetInt32() == 1);
        await Helpers.Eventually(async () => (await Profile(a, a.Id)).GetProperty("followingCount").GetInt32() == 1);
        await Task.Delay(500); // geç gelen bir kopya sayacı şişirmesin
        Assert.Equal(1, (await Profile(a, b.Id)).GetProperty("followersCount").GetInt32());

        Assert.True((await a.Client.DeleteAsync($"/api/social/follows/{b.Id}")).IsSuccessStatusCode);
        await Helpers.Eventually(async () => (await Profile(a, b.Id)).GetProperty("followersCount").GetInt32() == 0);
    }

    [Fact]
    public async Task Rating_flows_to_post_average_and_author_score()
    {
        var owner = await _f.CreateUserAsync();
        var a = await _f.CreateUserAsync();
        var b = await _f.CreateUserAsync();
        var p1 = await owner.CreateImagePostAsync();
        var p2 = await owner.CreateImagePostAsync();

        // Yanıt, kullanıcı anında görsün diye ortalamayı aynı istekte döner
        var first = await (await a.Client.PostAsJsonAsync("/api/ratings", new { postId = p1, score = 8.0 })).Json();
        Assert.Equal(8.0, first.GetProperty("averageRating").GetDouble());

        await b.Client.PostAsJsonAsync("/api/ratings", new { postId = p1, score = 6.0 });
        await a.Client.PostAsJsonAsync("/api/ratings", new { postId = p2, score = 10.0 });

        // Post kartı: (8+6)/2 = 7 ; profil skoru oy ağırlıklı: (8+6+10)/3 = 8
        await Helpers.Eventually(async () => (await owner.Client.GetPostAsync(p1)).GetProperty("averageRating").GetDouble() == 7.0);
        await Helpers.Eventually(async () => (await Profile(owner, owner.Id)).GetProperty("userScore").GetDouble() == 8.0);

        // Oy geri çekilince her iki değer de yeniden hesaplanır: p1 = 6, profil = (6+10)/2 = 8
        await b.Client.DeleteAsync($"/api/ratings/{p1}");
        await a.Client.DeleteAsync($"/api/ratings/{p1}");
        await Helpers.Eventually(async () => (await owner.Client.GetPostAsync(p1)).GetProperty("totalVotes").GetInt32() == 0);
        await Helpers.Eventually(async () => (await Profile(owner, owner.Id)).GetProperty("userScore").GetDouble() == 10.0);
    }

    // ── Bildirimler ─────────────────────────────────────────────────────────

    [Fact]
    public async Task Rating_notifies_owner_once_and_disappears_when_withdrawn()
    {
        var owner = await _f.CreateUserAsync();
        var fan = await _f.CreateUserAsync();
        var postId = await owner.CreateImagePostAsync();

        await fan.Client.PostAsJsonAsync("/api/ratings", new { postId, score = 7.0 });
        await fan.Client.PostAsJsonAsync("/api/ratings", new { postId, score = 9.5 }); // fikrini değiştirdi

        await Helpers.Eventually(async () =>
        {
            var items = await Notifications(owner);
            return items.Count == 1 && items[0].GetProperty("score").GetDouble() == 9.5;
        });
        var n = (await Notifications(owner))[0];
        Assert.Equal(1, n.GetProperty("type").GetInt32()); // PostRated
        Assert.Equal(fan.Username, n.GetProperty("actorUsername").GetString());

        await fan.Client.DeleteAsync($"/api/ratings/{postId}");
        await Helpers.Eventually(async () => (await Notifications(owner)).Count == 0);
    }

    [Fact]
    public async Task Comment_and_reply_notifications_follow_the_rules()
    {
        var owner = await _f.CreateUserAsync();
        var a = await _f.CreateUserAsync();
        var b = await _f.CreateUserAsync();
        var postId = await owner.CreateImagePostAsync();

        await Comment(owner, postId, "kendi kombinime yorum");          // kendi eylemi: bildirim yok
        var c1 = await Comment(a, postId, "çok güzel olmuş");          // owner: PostCommented
        var reply = await Comment(b, postId, "katılıyorum", c1);       // a: CommentReplied, owner: PostCommented

        await Helpers.Eventually(async () => (await Notifications(owner)).Count == 2 && (await Notifications(a)).Count == 1);
        Assert.All(await Notifications(owner), x => Assert.Equal(2, x.GetProperty("type").GetInt32()));
        var toA = (await Notifications(a))[0];
        Assert.Equal(3, toA.GetProperty("type").GetInt32());
        Assert.Equal("katılıyorum", toA.GetProperty("preview").GetString());
        Assert.Empty(await Notifications(b));

        // Yorum silinince ona (ve yanıtlarına) ait bildirimler de kalkar
        await a.Client.DeleteAsync($"/api/posts/{postId}/comments/{c1}");
        await Helpers.Eventually(async () => (await Notifications(owner)).Count == 0 && (await Notifications(a)).Count == 0);
    }

    [Fact]
    public async Task Comment_like_and_follow_notifications_are_removed_when_undone()
    {
        var author = await _f.CreateUserAsync();
        var fan = await _f.CreateUserAsync();
        var postId = await author.CreateImagePostAsync();
        var commentId = await Comment(author, postId, "beğenilecek yorum");

        await author.Client.PostAsync($"/api/posts/{postId}/comments/{commentId}/likes", null); // kendi yorumunu beğenmek: bildirim yok
        await fan.Client.PostAsync($"/api/posts/{postId}/comments/{commentId}/likes", null);
        await fan.Client.PostAsJsonAsync("/api/social/follows", new { followingId = author.Id });

        await Helpers.Eventually(async () => (await Notifications(author)).Count == 2);
        var types = (await Notifications(author)).Select(x => x.GetProperty("type").GetInt32()).OrderBy(x => x).ToList();
        Assert.Equal(new[] { 4, 5 }, types); // CommentLiked, NewFollower

        await fan.Client.DeleteAsync($"/api/posts/{postId}/comments/{commentId}/likes");
        await fan.Client.DeleteAsync($"/api/social/follows/{author.Id}");
        await Helpers.Eventually(async () => (await Notifications(author)).Count == 0);
    }

    [Fact]
    public async Task Unread_count_and_mark_read_only_touch_own_notifications()
    {
        var owner = await _f.CreateUserAsync();
        var other = await _f.CreateUserAsync();
        var f1 = await _f.CreateUserAsync();
        var f2 = await _f.CreateUserAsync();
        await f1.Client.PostAsJsonAsync("/api/social/follows", new { followingId = owner.Id });
        await f2.Client.PostAsJsonAsync("/api/social/follows", new { followingId = owner.Id });
        await f1.Client.PostAsJsonAsync("/api/social/follows", new { followingId = other.Id });

        await Helpers.Eventually(async () => await UnreadCount(owner) == 2 && await UnreadCount(other) == 1);

        var page = await (await owner.Client.GetAsync("/api/notifications")).Json();
        Assert.Equal(2, page.GetProperty("unreadCount").GetInt32());
        var firstId = page.GetProperty("items")[0].GetProperty("id").GetGuid();

        // Başkasının bildirim kimliğiyle okundu işaretleme hiçbir şey değiştirmez
        var otherId = (await (await other.Client.GetAsync("/api/notifications")).Json()).GetProperty("items")[0].GetProperty("id").GetGuid();
        await owner.Client.PostAsJsonAsync("/api/notifications/read", new { ids = new[] { otherId } });
        Assert.Equal(1, await UnreadCount(other));

        await owner.Client.PostAsJsonAsync("/api/notifications/read", new { ids = new[] { firstId } });
        Assert.Equal(1, await UnreadCount(owner));
        await owner.Client.PostAsync("/api/notifications/read", JsonContent.Create(new { }));
        Assert.Equal(0, await UnreadCount(owner));
        Assert.Equal(1, await UnreadCount(other));
    }

    // ── Altyapı garantileri ─────────────────────────────────────────────────

    [Fact]
    public async Task Redelivered_message_is_applied_exactly_once()
    {
        var a = await _f.CreateUserAsync();
        var b = await _f.CreateUserAsync();
        var bus = _f.Services.GetRequiredService<IBus>();

        // Kuyruk "en az bir kez" teslim eder: aynı mesaj (aynı MessageId) üç kez gelsin
        var evt = new UserFollowedIntegrationEvent(Guid.NewGuid(), a.Id, b.Id, DateTime.UtcNow);
        var messageId = Guid.NewGuid();
        for (int i = 0; i < 3; i++)
            await bus.Publish(evt, ctx => ctx.MessageId = messageId);

        await Helpers.Eventually(async () => (await Profile(a, b.Id)).GetProperty("followersCount").GetInt32() == 1);
        await Task.Delay(700);
        Assert.Equal(1, (await Profile(a, b.Id)).GetProperty("followersCount").GetInt32());
        Assert.Single(await Notifications(b));
    }

    [Fact]
    public async Task Outbox_is_drained_after_interactions()
    {
        var owner = await _f.CreateUserAsync();
        var fan = await _f.CreateUserAsync();
        var postId = await owner.CreateImagePostAsync();
        await fan.Client.PostAsJsonAsync("/api/ratings", new { postId, score = 8.5 });
        var c = await Comment(fan, postId, "outbox testi");
        await owner.Client.PostAsync($"/api/posts/{postId}/comments/{c}/likes", null);

        var cs = _f.Services.GetRequiredService<IConfiguration>().GetConnectionString("DefaultConnection");
        await Helpers.Eventually(async () =>
        {
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = string.Join(" + ", new[] { "users", "posts", "comments", "ratings", "social" }
                .Select(s => $"(SELECT COUNT(*) FROM [{s}].[OutboxMessages] WHERE ProcessedAt IS NULL)"));
            cmd.CommandText = "SELECT " + cmd.CommandText;
            return (int)(await cmd.ExecuteScalarAsync())! == 0;
        });
    }

    // ── Yardımcılar ─────────────────────────────────────────────────────────

    private static async Task<Guid> Comment(TestUser u, Guid postId, string content, Guid? parent = null)
    {
        var res = await u.Client.PostAsJsonAsync($"/api/posts/{postId}/comments", new { content, parentCommentId = parent });
        var json = await res.Json();
        Assert.True(res.IsSuccessStatusCode, json.ToString());
        return json.GetProperty("commentId").GetGuid();
    }

    private static async Task<int> CommentsCount(TestUser u, Guid postId) =>
        (await u.Client.GetPostAsync(postId)).GetProperty("commentsCount").GetInt32();

    private static async Task<int> LikeCount(TestUser u, Guid postId, Guid commentId)
    {
        var list = (await (await u.Client.GetAsync($"/api/posts/{postId}/comments?pageSize=50")).Json()).GetProperty("value");
        return list.EnumerateArray().First(c => c.GetProperty("commentId").GetGuid() == commentId).GetProperty("likeCount").GetInt32();
    }

    private static async Task<JsonElement> Profile(TestUser viewer, Guid userId) =>
        await (await viewer.Client.GetAsync($"/api/users/profile/{userId}")).Json();

    private static async Task<List<JsonElement>> Notifications(TestUser u) =>
        (await (await u.Client.GetAsync("/api/notifications")).Json()).GetProperty("items").EnumerateArray().ToList();

    private static async Task<int> UnreadCount(TestUser u) =>
        (await (await u.Client.GetAsync("/api/notifications/unread-count")).Json()).GetInt32();
}
