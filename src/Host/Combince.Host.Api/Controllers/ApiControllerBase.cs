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

        var code = statusCode == HttpStatusCode.OK ? HttpStatusCode.BadRequest : statusCode;
        return StatusCode((int)code, new { statusCode = (int)code, message = error, detail = error });
    }
}
