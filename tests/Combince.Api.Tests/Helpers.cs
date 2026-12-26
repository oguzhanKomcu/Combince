using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Combince.Api.Tests;

public static class Helpers
{
    public static MultipartFormDataContent PostForm(byte[] file, string fileName, string contentType,
        string? description = "Test kombin", string[]? tags = null, int audience = 0, byte[]? poster = null)
    {
        var form = new MultipartFormDataContent();
        var fc = new ByteArrayContent(file);
        fc.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(fc, "File", fileName);
        if (poster != null)
        {
            var pc = new ByteArrayContent(poster);
            pc.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            form.Add(pc, "Poster", "poster.jpg");
        }
        if (description != null) form.Add(new StringContent(description), "Description");
        foreach (var t in tags ?? Array.Empty<string>()) form.Add(new StringContent(t), "Tags");
        form.Add(new StringContent(audience.ToString()), "Audience");
        return form;
    }

    public static async Task<JsonElement> Json(this HttpResponseMessage res)
    {
        var text = await res.Content.ReadAsStringAsync();
        return string.IsNullOrWhiteSpace(text) ? default : JsonDocument.Parse(text).RootElement.Clone();
    }

    public static async Task<Guid> CreateImagePostAsync(this TestUser user, int audience = 0, string[]? tags = null)
    {
        var res = await user.Client.PostAsync("/api/Posts", PostForm(TestMedia.Image(1080, 1350), "a.jpg", "image/jpeg", tags: tags, audience: audience));
        var body = await res.Content.ReadAsStringAsync();
        Assert.True(res.IsSuccessStatusCode, "create post failed: " + body);
        return JsonDocument.Parse(body).RootElement.GetProperty("postId").GetGuid();
    }

    /// <summary>Olay tabanlı (asenkron) güncellemeler için kısa süre bekleyerek tekrar dener.</summary>
    public static async Task Eventually(Func<Task<bool>> condition, int timeoutMs = 5000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < until)
        {
            if (await condition()) return;
            await Task.Delay(100);
        }
        Assert.True(await condition(), "Koşul zaman aşımına kadar sağlanmadı.");
    }

    public static async Task<JsonElement> GetPostAsync(this HttpClient client, Guid postId) =>
        await (await client.GetAsync($"/api/Posts/{postId}")).Json();
}
