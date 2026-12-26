using Combince.Modules.Posts.Core.Abstractions;
using Combince.Modules.Posts.Core.Entities;
using Combince.Modules.Posts.Core.Features.Posts.Commands;
using Combince.Modules.Posts.Core.Features.Posts.Commands.DeletePost;
using Combince.Modules.Posts.Core.Features.Posts.Commands.UpdatePost;
using Combince.Modules.Posts.Core.Features.Queries.GetPosts;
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

    /// <summary>Yeni kombin paylaşır (resim veya video). Medya sunucuda doğrulanır, WebP'ye çevrilir, küçük resmi üretilir.</summary>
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
    /// Kombin akışı (en yeni önce). Yazar adı/avatarı, yorum sayısı, benim puanım ve kaydettim mi bilgileri dahil gelir.
    /// </summary>
    /// <param name="audience">0=Unisex, 1=Kadın, 2=Erkek. Kadın/Erkek seçilince unisex kombinler de listelenir.</param>
    /// <param name="userId">Sadece bu kullanıcının kombinleri (profil sayfası).</param>
    [HttpGet]
    public async Task<ActionResult<Combince.Modules.Posts.Core.Common.Result<PagedList<PostDto>>>> GetPosts(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] PostAudience? audience = null,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var query = new GetPostsQuery(page, pageSize, CurrentUserId, userId, audience);
        return await _mediator.Send(query, cancellationToken);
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

    /// <summary>Kombini siler (sadece sahibi). Yorumları ve puanları olayla temizlenir.</summary>
    [Authorize]
    [HttpDelete("{postId:guid}")]
    public async Task<IActionResult> DeletePost([FromRoute] Guid postId, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new DeletePostCommand(postId, RequiredUserId), cancellationToken);
        return Respond(result.IsSuccess, result.Value, result.Error, result.StatusCode);
    }
}
