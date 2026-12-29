using Combince.Modules.Posts.Core.Abstractions;
using Combince.Modules.Posts.Core.Entities;
using Combince.Modules.Posts.Core.Features.Posts.Commands;
using Combince.Modules.Posts.Core.Features.Posts.Commands.DeletePost;
using Combince.Modules.Posts.Core.Features.Posts.Commands.UpdatePost;
using Combince.Modules.Posts.Core.Features.Moderation;
using Combince.Modules.Posts.Core.Features.Queries.GetPosts;
using Combince.Modules.Posts.Core.Features.Queries.Leaderboard;
using Combince.Modules.Posts.Core.Features.Themes;
using Combince.Shared.Core.Contracts;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Combince.Host.Api.Controllers;

/// <summary>Multipart form alanları. UserId kasıtlı olarak YOK: JWT'den alınır.</summary>
public class CreatePostForm
{
    public string? Description { get; set; }
    public IFormFile? File { get; set; }
    /// <summary>İsteğe bağlı video kapak görseli (istemci üretirse sunucu ffmpeg'e gerek duymaz).</summary>
    public IFormFile? Poster { get; set; }
    public List<string>? Tags { get; set; }
    public PostAudience Audience { get; set; } = PostAudience.Unisex;
}

[ApiController]
[Route("api/[controller]")]
public class PostsController : ApiControllerBase
{
    private const long MaxRequestBytes = BusinessRules.Media.VideoMaxBytes + 20L * 1024 * 1024;
    private readonly IMediator _mediator;

    public PostsController(IMediator mediator) => _mediator = mediator;

    /// <summary>Yeni gönderi paylaşır (resim veya video). Medya sunucuda doğrulanır, WebP'ye çevrilir, küçük resmi üretilir.</summary>
    [Authorize]
    [HttpPost]
    [EnableRateLimiting(BusinessRules.RateLimits.Uploads)]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> CreatePost([FromForm] CreatePostForm form, CancellationToken cancellationToken)
    {
        if (form.File == null || form.File.Length == 0)
            return Respond(false, null, "Bir resim veya video seçmelisin.", System.Net.HttpStatusCode.BadRequest);

        await using var fileStream = form.File.OpenReadStream();
        await using var posterStream = form.Poster?.OpenReadStream();

        var command = new CreatePostCommand(
            RequiredUserId,
            form.Description,
            new MediaUpload(fileStream, form.File.Length, form.File.FileName, form.File.ContentType),
            form.Poster == null ? null : new MediaUpload(posterStream!, form.Poster.Length, form.Poster.FileName, form.Poster.ContentType),
            form.Tags,
            form.Audience);

        var result = await _mediator.Send(command, cancellationToken);
        return Respond(result.IsSuccess, result.Value, result.Error, result.StatusCode);
    }

    /// <summary>
    /// Gönderi akışı (en yeni önce). Yazar adı/avatarı, yorum sayısı, benim puanım ve kaydettim mi bilgileri dahil gelir.
    /// </summary>
    /// <param name="audience">0=Unisex, 1=Kadın, 2=Erkek. Kadın/Erkek seçilince unisex kombinler de listelenir.</param>
    /// <param name="userId">Sadece bu kullanıcının gönderileri (profil sayfası).</param>
    /// <param name="tag">Hashtag filtresi, ör. "kombin" (# işareti olsa da olur).</param>
    /// <param name="since">Sadece bu andan sonra paylaşılanlar (ISO-8601). Tema sayfası haftanın başlangıcını verir.</param>
    [HttpGet]
    public async Task<ActionResult<Combince.Modules.Posts.Core.Common.Result<PagedList<PostDto>>>> GetPosts(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] PostAudience? audience = null,
        [FromQuery] Guid? userId = null,
        [FromQuery] string? tag = null,
        [FromQuery] DateTime? since = null,
        CancellationToken cancellationToken = default)
    {
        var query = new GetPostsQuery(page, pageSize, CurrentUserId, userId, audience, tag, since);
        return await _mediator.Send(query, cancellationToken);
    }

    /// <summary>
    /// Keşfet için hashtag listesi. sort=0 gündem (son 24 saat + 7 gün ağırlıklı), sort=1 en çok kullanılan.
    /// q verilirse önek araması yapar ("kom" -> #kombin). audience: 1=Kadın, 2=Erkek (unisex gönderiler dahil).
    /// </summary>
    [HttpGet("hashtags")]
    public async Task<IActionResult> GetHashtags(
        [FromQuery] Combince.Modules.Posts.Core.Features.Queries.Hashtags.HashtagSort sort = Combince.Modules.Posts.Core.Features.Queries.Hashtags.HashtagSort.Trending,
        [FromQuery] PostAudience? audience = null,
        [FromQuery] string? q = null,
        [FromQuery] int limit = 30,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(new Combince.Modules.Posts.Core.Features.Queries.Hashtags.GetHashtagsQuery(sort, audience, q, limit), cancellationToken);
        return Respond(result.IsSuccess, result.Value, result.Error, result.StatusCode);
    }

    /// <summary>
    /// Günün / haftanın / ayın en iyi gönderileri. period=0 bugün, 1 bu hafta, 2 bu ay (Türkiye saatiyle takvim dönemi).
    /// Sıra ağırlıklı (Bayes) ortalamaya göredir; en az 2 oy gerekir. resetsAt: sıralamanın sıfırlanacağı an.
    /// </summary>
    [HttpGet("leaderboard")]
    public async Task<IActionResult> GetLeaderboard(
        [FromQuery] LeaderboardPeriod period = LeaderboardPeriod.Day,
        [FromQuery] PostAudience? audience = null,
        [FromQuery] int limit = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(new GetLeaderboardQuery(period, audience, limit, CurrentUserId), cancellationToken);
        return Respond(result.IsSuccess, result.Value, result.Error, result.StatusCode);
    }

    /// <summary>
    /// Bu haftanın teması: etiketi, bitiş anı, katılımcıların sıralaması (genel sıralamayla aynı kural) ve
    /// geçen haftanın kazananı. Temaya katılmak = hafta içinde gönderiye temanın etiketini eklemek.
    /// </summary>
    [HttpGet("themes/current")]
    public async Task<IActionResult> GetCurrentTheme(CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new GetCurrentThemeQuery(CurrentUserId), cancellationToken);
        return Respond(result.IsSuccess, result.Value, result.Error, result.StatusCode);
    }

    /// <summary>Kullanıcının kazandığı haftalık tema rozetleri (en yeni önce).</summary>
    [HttpGet("themes/badges/{userId:guid}")]
    public async Task<IActionResult> GetThemeBadges([FromRoute] Guid userId, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new GetUserThemeBadgesQuery(userId), cancellationToken);
        return Respond(result.IsSuccess, result.Value, result.Error, result.StatusCode);
    }

    [HttpGet("{postId:guid}")]
    public async Task<IActionResult> GetPost([FromRoute] Guid postId, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new GetPostByIdQuery(postId, CurrentUserId), cancellationToken);
        return Respond(result.IsSuccess, result.Value, result.Error, result.StatusCode);
    }

    /// <summary>Açıklama, etiket veya kategori günceller (sadece sahibi).</summary>
    [Authorize]
    [HttpPut("{postId:guid}")]
    [EnableRateLimiting(BusinessRules.RateLimits.Writes)]
    public async Task<IActionResult> UpdatePost([FromRoute] Guid postId, [FromBody] UpdatePostRequest request, CancellationToken cancellationToken)
    {
        var command = new UpdatePostCommand(postId, RequiredUserId, request.Description, request.Tags, request.Audience);
        var result = await _mediator.Send(command, cancellationToken);
        return Respond(result.IsSuccess, null, result.Error, result.StatusCode);
    }

    /// <summary>Gönderiyi siler (sadece sahibi). Yorumları ve puanları olayla temizlenir.</summary>
    [Authorize]
    [HttpDelete("{postId:guid}")]
    public async Task<IActionResult> DeletePost([FromRoute] Guid postId, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new DeletePostCommand(postId, RequiredUserId), cancellationToken);
        return Respond(result.IsSuccess, result.Value, result.Error, result.StatusCode);
    }

    /// <summary>
    /// Gönderiyi şikayet eder. Sebep: 0=Spam, 1=Çıplaklık/cinsel içerik, 2=Şiddet, 3=Taciz/zorbalık, 4=Nefret söylemi, 5=Diğer.
    /// Aynı kişi tekrar şikayet ederse hata dönmez. Yeterince farklı kişi şikayet edince gönderi incelemeye kadar gizlenir.
    /// </summary>
    [Authorize]
    [HttpPost("{postId:guid}/report")]
    [EnableRateLimiting(BusinessRules.RateLimits.Writes)]
    public async Task<IActionResult> ReportPost([FromRoute] Guid postId, [FromBody] ReportPostRequest request, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new ReportPostCommand(postId, RequiredUserId, request.Reason, request.Note), cancellationToken);
        return Respond(result.IsSuccess, result.Value, result.Error, result.StatusCode);
    }
}
