using System.Net;
using Combince.Modules.Social.Core.Common;
using Combince.Modules.Social.Core.Features.Notifications;
using Combince.Shared.Core.Extensions;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Combince.Host.Api.Controllers;

/// <summary>
/// Etkinlik bildirimleri (puan, yorum, yanıt, yorum beğenisi, yeni takipçi).
/// Bildirimler etkileşim olaylarından arka planda üretilir; bu uç noktalar sadece okur ve okundu işaretler.
/// </summary>
[Authorize]
[ApiController]
[Route("api/notifications")]
public class NotificationsController : ControllerBase
{
    private readonly IMediator _mediator;
    public NotificationsController(IMediator mediator) => _mediator = mediator;

    /// <summary>Giriş yapan kullanıcının bildirimleri, en yeni önce. Yanıtta okunmamış sayısı da döner.</summary>
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        ToResult(await _mediator.Send(new GetNotificationsQuery(User.GetUserId(), page, pageSize), ct));

    /// <summary>Okunmamış bildirim sayısı (rozet için hafif uç nokta).</summary>
    [HttpGet("unread-count")]
    public async Task<IActionResult> UnreadCount(CancellationToken ct = default) =>
        ToResult(await _mediator.Send(new GetUnreadNotificationCountQuery(User.GetUserId()), ct));

    /// <summary>Bildirimleri okundu işaretler. Gövde boşsa veya ids verilmezse hepsi okundu olur.</summary>
    [HttpPost("read")]
    public async Task<IActionResult> MarkRead([FromBody] MarkReadRequest? body, CancellationToken ct = default) =>
        ToResult(await _mediator.Send(new MarkNotificationsReadCommand(User.GetUserId(), body?.Ids), ct));

    public record MarkReadRequest(List<Guid>? Ids);

    private IActionResult ToResult<T>(Result<T> result) => result.IsSuccess
        ? Ok(result.Value)
        : result.StatusCode switch
        {
            HttpStatusCode.NotFound => NotFound(result),
            HttpStatusCode.Unauthorized => Unauthorized(result),
            _ => BadRequest(result)
        };
}
