using Combince.Host.Api.Extensions;
using Combince.Host.Api.Middlewares;
using Combince.Modules.Users.Core.Abstractions;
using Combince.Modules.Users.Infrastructure;
using Combince.Modules.Users.Infrastructure.Services;
using Combince.Shared.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Combince.Modules.Posts.Infrastructure;
using Combince.Modules.PostComments.Infrastructure;
using Combince.Modules.Ratings.Infrastructure;
using Combince.Modules.Social.Infrastructure;
using Microsoft.OpenApi;
using Serilog;
using System.Text;
using MassTransit;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Combince.Modules.Posts.Infrastructure.Media;
using Combince.Shared.Core.Contracts;

var builder = WebApplication.CreateBuilder(args);

// Altyapı gürültüsünü kıs: EF her SQL komutunu (outbox yoklaması dahil, 2 sn'de bir) INF olarak yazıyordu.
// Uygulama logları ve [event] satırları Information seviyesinde kalır.
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore", Serilog.Events.LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.AspNetCore", Serilog.Events.LogEventLevel.Warning)
    .MinimumLevel.Override("MassTransit", Serilog.Events.LogEventLevel.Warning)
    .WriteTo.Console()
    .CreateLogger();

builder.Host.UseSerilog();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<ITokenBlacklistService, TokenBlacklistService>();
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Configuration.AddJsonFile("Configs/errors.json", optional: false, reloadOnChange: true);

builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Combince Host API",
        Version = "v1"
    });


    options.AddSecurityDefinition("bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "JWT Authorization header using the Bearer scheme."
    });

    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("bearer", document)] = []
    });
});

builder.Services.AddSharedInfrastructure(builder.Configuration);
builder.Services.AddUsersModule(builder.Configuration);
builder.Services.AddPostsModule(builder.Configuration);
builder.Services.AddPostCommentsModule(builder.Configuration);
builder.Services.AddRatingsModule(builder.Configuration);
builder.Services.AddSocialModule(builder.Configuration);
builder.Services.AddSecurityInfrastructure(builder.Configuration);

// ── Performans: JSON cevaplarını Brotli/Gzip ile sıkıştır (feed cevabı ~%80 küçülür) ──
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
});
builder.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);

// ── Video yüklemeleri için Kestrel gövde limiti (uç bazında [RequestSizeLimit] ile daraltılır) ──
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = BusinessRules.Media.VideoMaxBytes + 20L * 1024 * 1024);

// ── Spam/kötüye kullanım koruması: kullanıcı (yoksa IP) başına limitler ──
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (ctx, ct) =>
    {
        ctx.HttpContext.Response.ContentType = "application/json";
        await ctx.HttpContext.Response.WriteAsync(
            "{\"statusCode\":429,\"message\":\"Çok hızlı işlem yapıyorsun, biraz bekleyip tekrar dene.\",\"detail\":\"Çok hızlı işlem yapıyorsun, biraz bekleyip tekrar dene.\"}", ct);
    };

    static string PartitionKey(HttpContext http) =>
        http.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
        ?? http.Connection.RemoteIpAddress?.ToString() ?? "anon";

    var limits = builder.Configuration.GetSection("RateLimits");
    options.AddPolicy(BusinessRules.RateLimits.Uploads, http => RateLimitPartition.GetFixedWindowLimiter(PartitionKey(http),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.GetValue("UploadsPer10Min", 10), Window = TimeSpan.FromMinutes(10) }));
    options.AddPolicy(BusinessRules.RateLimits.Comments, http => RateLimitPartition.GetFixedWindowLimiter(PartitionKey(http),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.GetValue("CommentsPerMinute", 10), Window = TimeSpan.FromMinutes(1) }));
    options.AddPolicy(BusinessRules.RateLimits.Writes, http => RateLimitPartition.GetFixedWindowLimiter(PartitionKey(http),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.GetValue("WritesPerMinute", 60), Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();


app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseMiddleware<TokenBlacklistMiddleware>();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Combince API v1");
    });
}

app.UseResponseCompression();

// ── Medya dosyaları: adlar GUID olduğu için içerik asla değişmez -> 1 yıl "immutable" önbellek.
//    Telefon aynı görseli ikinci kez ağdan indirmez. Range istekleri (video ileri sarma) otomatik desteklenir.
{
    var mediaOptions = app.Services.GetRequiredService<IOptions<MediaOptions>>().Value;
    var mediaRoot = LocalMediaService.ResolveRoot(mediaOptions, app.Environment);
    Directory.CreateDirectory(mediaRoot);
    var contentTypes = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
    contentTypes.Mappings[".webp"] = "image/webp";
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(mediaRoot),
        RequestPath = mediaOptions.RequestPath,
        ContentTypeProvider = contentTypes,
        OnPrepareResponse = ctx =>
        {
            ctx.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            ctx.Context.Response.Headers.AccessControlAllowOrigin = "*";
        }
    });
    // Eski /uploads/... yolları (wwwroot)
    if (Directory.Exists(Path.Combine(app.Environment.ContentRootPath, "wwwroot")))
        app.UseStaticFiles();
}

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}
app.UseAuthentication(); 
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();

if (app.Configuration.GetValue<bool>("ApplyMigrations"))
{
    await app.ApplyMigrationsAsync();
}

app.Run();

// Entegrasyon testleri (WebApplicationFactory) için
public partial class Program { }
