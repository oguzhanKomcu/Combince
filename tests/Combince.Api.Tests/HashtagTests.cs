using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Combince.Api.Tests;

/// <summary>
/// Hashtag kuralları: açıklamadaki #etiketler de sayılır, etiket akışı, gündem/popüler sıralama,
/// kadın/erkek filtresi, düzenleme ve silmenin dizine yansıması.
/// Testler aynı veritabanını paylaştığı için her test kendine özgü bir etiket öneki kullanır
/// (önek araması ayrı önbellek anahtarı da demektir).
/// </summary>
[Collection("api")]
public class HashtagTests
{
    private readonly ApiFactory _f;
    public HashtagTests(ApiFactory f) => _f = f;

    private static string Prefix() => "t" + Guid.NewGuid().ToString("N")[..8];

    [Fact]
    public async Task Hashtags_in_description_are_indexed_with_explicit_tags_and_feed_filters_by_tag()
    {
        var u = await _f.CreateUserAsync();
        var p = Prefix();

        // Etiket alanı + açıklama: "#Kombin" ve "#KOMBİN" aynı etikete normalize olur
        var res = await u.Client.PostAsync("/api/Posts", Helpers.PostForm(TestMedia.Image(1080, 1350), "a.jpg", "image/jpeg",
            description: $"Bugün böyle çıktım #{p}Kombin #{p}Sonbahar", tags: new[] { $"#{p}kombin", $"{p}İstanbul" }));
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        var postId = (await res.Json()).GetProperty("postId").GetGuid();

        var post = await u.Client.GetPostAsync(postId);
        var tags = post.GetProperty("tags").EnumerateArray().Select(t => t.GetString()).ToList();
        Assert.Equal(new[] { $"{p}kombin", $"{p}istanbul", $"{p}sonbahar" }, tags);

        var other = await u.CreateImagePostAsync(tags: new[] { $"{p}yemek" });

        // Etiket akışı: "#" ile ve büyük harfle sorulsa da aynı
        var feed = await Feed(u, $"tag=%23{p}Kombin");
        Assert.Contains(postId, feed);
        Assert.DoesNotContain(other, feed);
    }

    [Fact]
    public async Task Trending_ranks_recent_usage_and_popular_ranks_total_usage()
    {
        var u = await _f.CreateUserAsync();
        var p = Prefix();
        for (int i = 0; i < 3; i++) await u.CreateImagePostAsync(tags: new[] { $"{p}a" });
        for (int i = 0; i < 2; i++) await u.CreateImagePostAsync(tags: new[] { $"{p}b" });
        await u.CreateImagePostAsync(tags: new[] { $"{p}c", $"{p}a" });

        var list = await Hashtags(u, $"q={p}");
        Assert.Equal(new[] { $"{p}a", $"{p}b", $"{p}c" }, list.Select(x => x.Tag));
        var a = list[0];
        Assert.Equal(4, a.PostCount);
        Assert.Equal(4, a.LastDayCount);
        Assert.Equal(4, a.LastWeekCount);

        var popular = await Hashtags(u, $"q={p}&sort=1");
        Assert.Equal(new[] { $"{p}a", $"{p}b", $"{p}c" }, popular.Select(x => x.Tag));

        // limit uygulanır, aşırı limit 50'ye kırpılır
        Assert.Single(await Hashtags(u, $"q={p}&limit=1"));
        Assert.Equal(HttpStatusCode.OK, (await u.Client.GetAsync($"/api/Posts/hashtags?q={p}&limit=5000")).StatusCode);
    }

    [Fact]
    public async Task Audience_filter_counts_that_audience_plus_unisex()
    {
        var u = await _f.CreateUserAsync();
        var p = Prefix();
        await u.CreateImagePostAsync(audience: 1, tags: new[] { $"{p}x" });   // kadın
        await u.CreateImagePostAsync(audience: 2, tags: new[] { $"{p}x" });   // erkek
        await u.CreateImagePostAsync(audience: 0, tags: new[] { $"{p}x" });   // herkes
        await u.CreateImagePostAsync(audience: 2, tags: new[] { $"{p}y" });   // sadece erkek

        var women = await Hashtags(u, $"q={p}&audience=1");
        Assert.Equal(2, women.Single(x => x.Tag == $"{p}x").PostCount);
        Assert.DoesNotContain(women, x => x.Tag == $"{p}y");

        var men = await Hashtags(u, $"q={p}&audience=2");
        Assert.Equal(2, men.Single(x => x.Tag == $"{p}x").PostCount);
        Assert.Equal(1, men.Single(x => x.Tag == $"{p}y").PostCount);

        var all = await Hashtags(u, $"q={p}");
        Assert.Equal(3, all.Single(x => x.Tag == $"{p}x").PostCount);
    }

    [Fact]
    public async Task Editing_and_deleting_a_post_updates_the_index()
    {
        var u = await _f.CreateUserAsync();
        var p = Prefix();
        var postId = await u.CreateImagePostAsync(tags: new[] { $"{p}eski" });

        // Etiketi değiştir: eski etiket listeden düşer, yeni gelir
        var upd = await u.Client.PutAsJsonAsync($"/api/Posts/{postId}", new { tags = new[] { $"{p}yeni" } });
        Assert.True(upd.IsSuccessStatusCode, await upd.Content.ReadAsStringAsync());
        var afterEdit = await Hashtags(u, $"q={p}&sort=1");
        Assert.Equal(new[] { $"{p}yeni" }, afterEdit.Select(x => x.Tag));
        Assert.Contains(postId, await Feed(u, $"tag={p}yeni"));
        Assert.DoesNotContain(postId, await Feed(u, $"tag={p}eski"));

        // Açıklamaya #etiket yazmak da etiket ekler
        await u.Client.PutAsJsonAsync($"/api/Posts/{postId}", new { description = $"güncel #{p}ek" });
        Assert.Contains(postId, await Feed(u, $"tag={p}ek"));

        // Silinen gönderi sayılmaz ve akışta görünmez
        Assert.True((await u.Client.DeleteAsync($"/api/Posts/{postId}")).IsSuccessStatusCode);
        Assert.Empty(await Hashtags(u, $"q={p}ye&sort=1"));
        Assert.DoesNotContain(postId, await Feed(u, $"tag={p}yeni"));
    }

    [Fact]
    public async Task Symbol_only_search_returns_empty_list()
    {
        var u = await _f.CreateUserAsync();
        Assert.Empty(await Hashtags(u, "q=%23%23"));
    }

    private record TagRow(string Tag, int PostCount, int LastDayCount, int LastWeekCount);

    private static async Task<List<TagRow>> Hashtags(TestUser u, string query)
    {
        var res = await u.Client.GetAsync($"/api/Posts/hashtags?{query}");
        Assert.True(res.StatusCode == HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        var json = await res.Json();
        return json.EnumerateArray().Select(e => new TagRow(
            e.GetProperty("tag").GetString()!,
            e.GetProperty("postCount").GetInt32(),
            e.GetProperty("lastDayCount").GetInt32(),
            e.GetProperty("lastWeekCount").GetInt32())).ToList();
    }

    private static async Task<List<Guid>> Feed(TestUser u, string query)
    {
        var json = (await (await u.Client.GetAsync($"/api/Posts?pageSize=50&{query}")).Json()).GetProperty("value");
        return json.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();
    }
}
