using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;

namespace Combince.Api.Tests;

/// <summary>
/// Gerçek API'yi bellek içinde ayağa kaldırır. Her test çalıştırması için LocalDB'de ayrı, geçici bir veritabanı açar
/// ve tüm migration'ları uygular. Medya dosyaları geçici klasöre yazılır. Bitince ikisi de silinir.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _dbName = $"CombinceTest_{Guid.NewGuid():N}";
    public string MediaRoot { get; } = Path.Combine(Path.GetTempPath(), $"combince_media_{Guid.NewGuid():N}");

    private string ConnectionString =>
        $"Server=(localdb)\\MSSQLLocalDB;Database={_dbName};Trusted_Connection=True;TrustServerCertificate=True;";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:DefaultConnection", ConnectionString);
        builder.UseSetting("ConnectionStrings:RedisConnection", "");
        builder.UseSetting("ApplyMigrations", "true");
        builder.UseSetting("Media:RootPath", MediaRoot);
        builder.UseSetting("Media:PublicBaseUrl", "http://cdn.test");
        // Testler hızlı art arda istek attığı için limitleri yükselt; rate limit ayrı testte düşük tutuluyor
        builder.UseSetting("RateLimits:CommentsPerMinute", "1000");
        builder.UseSetting("RateLimits:WritesPerMinute", "1000");
        builder.UseSetting("RateLimits:UploadsPer10Min", "1000");
    }

    public Task InitializeAsync()
    {
        _ = Server; // host'u (ve migration'ları) başlat
        return Task.CompletedTask;
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        SqlConnection.ClearAllPools();
        try
        {
            await using var conn = new SqlConnection("Server=(localdb)\\MSSQLLocalDB;Database=master;Trusted_Connection=True;TrustServerCertificate=True;");
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"IF DB_ID('{_dbName}') IS NOT NULL BEGIN ALTER DATABASE [{_dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_dbName}]; END";
            await cmd.ExecuteNonQueryAsync();
        }
        catch { /* test DB temizliği en iyi çaba */ }
        try { Directory.Delete(MediaRoot, true); } catch { }
    }

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Yeni kullanıcı kaydeder, giriş yapar ve Bearer token'lı bir istemci döner.</summary>
    public async Task<TestUser> CreateUserAsync(string? prefix = null)
    {
        var name = $"{prefix ?? "u"}{Guid.NewGuid():N}"[..20];
        var client = CreateClient();
        var reg = await client.PostAsJsonAsync("/api/users/register", new { email = $"{name}@test.com", username = name, password = "Passw0rd!", fullName = "Test " + name });
        var regBody = await reg.Content.ReadAsStringAsync();
        Assert.True(reg.IsSuccessStatusCode, "register failed: " + regBody);
        var userId = JsonDocument.Parse(regBody).RootElement.GetGuid();

        var login = await client.PostAsJsonAsync("/api/users/login", new { emailOrUsername = name, password = "Passw0rd!" });
        var loginJson = JsonDocument.Parse(await login.Content.ReadAsStringAsync()).RootElement;
        var token = loginJson.GetProperty("value").GetProperty("accessToken").GetString()!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return new TestUser(userId, name, client);
    }
}

public record TestUser(Guid Id, string Username, HttpClient Client);

[CollectionDefinition("api")]
public class ApiCollection : ICollectionFixture<ApiFactory> { }
