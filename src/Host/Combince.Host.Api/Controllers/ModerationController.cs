using Combince.Modules.Posts.Core.Features.Moderation;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Combince.Host.Api.Controllers;

/// <summary>
/// Şikayet inceleme (sadece moderatörler). Moderatörler yapılandırmadaki Moderation:AdminUserIds listesindeki
/// kullanıcı kimlikleridir; listede olmayan herkes 403 alır.
/// </summary>
[ApiController]
[Authorize]
[Route("api/[controller]")]
public class ModerationController : ApiControllerBase
{
    private readonly IMediator _mediator;
    private readonly HashSet<Guid> _admins;

    public ModerationController(IMediator mediator, IConfiguration configuration)
    {
        _mediator = mediator;
        _admins = (configuration.GetSection("Moderation:AdminUserIds").Get<string[]>() ?? Array.Empty<string>())
            .Select(s => Guid.TryParse(s, out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .ToHashSet();
    }

    private bool IsModerator => CurrentUserId is { } id && _admins.Contains(id);

    /// <summary>Bekleyen şikayeti olan gönderiler (en çok şikayet edilen önce), sebepler ve notlarla.</summary>
    [HttpGet("reports")]
    public async Task<IActionResult> GetReports([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken cancellationToken = default)
    {
        if (!IsModerator) return Forbid();
        var result = await _mediator.Send(new GetReportQueueQuery(page, pageSize), cancellationToken);
        return Respond(result.IsSuccess, result.Value, result.Error, result.StatusCode);
    }

    /// <summary>Karar: 0 = uygun (gönderi geri açılır), 1 = kaldır (gönderi silinir). Bekleyen şikayetler kapanır.</summary>
    [HttpPost("posts/{postId:guid}/resolve")]
    public async Task<IActionResult> Resolve([FromRoute] Guid postId, [FromBody] ResolveReportsRequest request, CancellationToken cancellationToken)
    {
        if (!IsModerator) return Forbid();
        var result = await _mediator.Send(new ResolveReportsCommand(postId, request.Decision), cancellationToken);
        return Respond(result.IsSuccess, result.Value, result.Error, result.StatusCode);
    }
}
