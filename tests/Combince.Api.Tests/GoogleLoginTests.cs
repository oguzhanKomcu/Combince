using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Combince.Modules.Users.Core.Abstractions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Combince.Api.Tests;

/// <summary>
/// Google ile giriş: Google'ın gerçek imza doğrulaması yerine sahte bir doğrulayıcı kullanılır;
/// kurallar (hesap açma, mevcut hesaba bağlama, doğrulanmamış e-posta, geçersiz token, kapalı ayar) gerçek API üzerinden test edilir.
/// </summary>
[Collection("api")]
public class GoogleLoginTests
{
    private readonly ApiFactory _f;
    public GoogleLoginTests(ApiFactory f) => _f = f;

    private sealed class FakeGoogleVerifier : IGoogleTokenVerifier
    {
        public Dictionary<string, GoogleIdentity> Tokens { get; } = new();
        public bool IsConfigured => true;

        public Task<GoogleIdentity?> VerifyAsync(string idToken, CancellationToken cancellationToken) =>
            Task.FromResult(Tokens.TryGetValue(idToken, out var identity) ? identity : null);
    }

    private (HttpClient Client, FakeGoogleVerifier Google) ClientWithFakeGoogle()
    {
        var fake = new FakeGoogleVerifier();
        var client = _f.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IGoogleTokenVerifier>(fake)))
            .CreateClient();
        return (client, fake);
    }

    private static async Task<JsonElement> CurrentUserAsync(HttpClient client, HttpResponseMessage googleResponse)
    {
        var body = await googleResponse.Content.ReadAsStringAsync();
        Assert.True(googleResponse.IsSuccessStatusCode, body);
        var token = JsonDocument.Parse(body).RootElement.GetProperty("accessToken").GetString();

        var request = new HttpRequestMessage(HttpMethod.Get, "/api/users/current");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var me = await client.SendAsync(request);
        Assert.True(me.IsSuccessStatusCode, await me.Content.ReadAsStringAsync());
        return JsonDocument.Parse(await me.Content.ReadAsStringAsync()).RootElement;
    }

    [Fact]
    public async Task First_google_login_creates_an_account_and_second_login_reuses_it()
    {
        var (client, google) = ClientWithFakeGoogle();
        var id = Guid.NewGuid().ToString("N")[..8];
        var email = $"Ayse.Yilmaz+{id}@gmail.com";
        google.Tokens["tok1"] = new GoogleIdentity("sub-" + id, email, true, "Ayşe Yılmaz", "https://lh3.googleusercontent.com/a/photo");

        var first = await CurrentUserAsync(client, await client.PostAsJsonAsync("/api/users/google", new { idToken = "tok1" }));
        Assert.Equal(email.ToLowerInvariant(), first.GetProperty("email").GetString());
        // E-postanın @ öncesi kullanıcı adı kurallarına çevrilir: harf/rakam/_ , en fazla 20 karakter
        Assert.Equal($"ayse_yilmaz_{id}"[..20], first.GetProperty("username").GetString());
        Assert.Equal("Ayşe Yılmaz", first.GetProperty("fullName").GetString());

        var second = await CurrentUserAsync(client, await client.PostAsJsonAsync("/api/users/google", new { idToken = "tok1" }));
        Assert.Equal(first.GetProperty("id").GetGuid(), second.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Google_login_with_the_email_of_an_existing_account_signs_into_that_account()
    {
        var existing = await _f.CreateUserAsync("gl");
        var (client, google) = ClientWithFakeGoogle();
        google.Tokens["tok2"] = new GoogleIdentity("sub-" + existing.Id, $"{existing.Username}@test.com", true, "Biri", null);

        var me = await CurrentUserAsync(client, await client.PostAsJsonAsync("/api/users/google", new { idToken = "tok2" }));
        Assert.Equal(existing.Id, me.GetProperty("id").GetGuid());
        Assert.Equal(existing.Username, me.GetProperty("username").GetString());

        // Hesap bağlandı; e-posta/şifre girişi de çalışmaya devam eder
        var login = await client.PostAsJsonAsync("/api/users/login", new { emailOrUsername = existing.Username, password = "Passw0rd!" });
        Assert.Contains("accessToken", await login.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Invalid_token_and_unverified_email_are_rejected()
    {
        var (client, google) = ClientWithFakeGoogle();
        google.Tokens["unverified"] = new GoogleIdentity("sub-unverified", "nobody@gmail.com", false, null, null);

        var invalid = await client.PostAsJsonAsync("/api/users/google", new { idToken = "not-a-real-token" });
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
        Assert.Contains("message", await invalid.Content.ReadAsStringAsync());

        var unverified = await client.PostAsJsonAsync("/api/users/google", new { idToken = "unverified" });
        Assert.Equal(HttpStatusCode.BadRequest, unverified.StatusCode);

        var empty = await client.PostAsJsonAsync("/api/users/google", new { idToken = "" });
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
    }

    [Fact]
    public async Task Google_login_is_unavailable_until_client_ids_are_configured()
    {
        // Gerçek doğrulayıcı, Auth:Google:ClientIds boş → kapalı
        var client = _f.WithWebHostBuilder(b => b.UseSetting("Auth:Google:ClientIds:0", "")).CreateClient();
        var res = await client.PostAsJsonAsync("/api/users/google", new { idToken = "anything" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, res.StatusCode);
    }
}
