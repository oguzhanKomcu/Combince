using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;

namespace Combince.Host.Api.Controllers;

/// <summary>
/// Ortak yardımcılar. KURAL: Kullanıcı kimliği HER ZAMAN JWT'den okunur; istek gövdesindeki/sorgudaki UserId alanları yok sayılır.
/// (Aksi halde herkes başkası adına yorum yapabilir, takip edebilir, post atabilirdi.)
/// </summary>
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>Giriş yapmış kullanıcının Id'si; anonim istekte null.</summary>
    protected Guid? CurrentUserId
    {
        get
        {
            var raw = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                      ?? User.FindFirst("sub")?.Value
                      ?? User.FindFirst("id")?.Value;
            return Guid.TryParse(raw, out var id) ? id : null;
        }
    }

    /// <summary>[Authorize] olan uçlarda kullanılır.</summary>
    protected Guid RequiredUserId =>
        CurrentUserId ?? throw new UnauthorizedAccessException("Geçerli bir kullanıcı kimliği bulunamadı.");

    /// <summary>Modüllerin kendi Result tipleri aynı şekle sahip; tek noktadan HTTP cevabına çevrilir.</summary>
    protected IActionResult Respond(bool isSuccess, object? value, string? error, HttpStatusCode statusCode)
    {
        if (isSuccess) return value is null ? Ok() : Ok(value);

        var status = statusCode == HttpStatusCode.OK ? HttpStatusCode.BadRequest : statusCode;
        return StatusCode((int)status, new { statusCode = (int)status, message = error, detail = error, code = ErrorCodeFor(error) });
    }

    /// <summary>İstemcinin kendi dilinde göstermesi gereken bilinen hatalar için sabit kod (sunucu mesajları sadece Türkçe).</summary>
    private static string? ErrorCodeFor(string? error) => error switch
    {
        Combince.Shared.Core.Moderation.ContentFilter.BlockedMessage => Combince.Shared.Core.Moderation.ContentFilter.ErrorCode,
        Combince.Modules.Posts.Core.Abstractions.MediaModerationResult.BlockedMessage => Combince.Modules.Posts.Core.Abstractions.MediaModerationResult.ErrorCode,
        _ => null
    };
}
