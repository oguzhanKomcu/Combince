using Combince.Modules.Posts.Core.Entities;

namespace Combince.Modules.Posts.Core.Abstractions;

/// <summary>Görsel denetiminin sonucu. Allowed=false ise gönderi yayınlanmaz, dosyalar silinir.</summary>
public record MediaModerationResult(bool Allowed, string? Label = null)
{
    public const string ErrorCode = "MEDIA_BLOCKED";
    public const string BlockedMessage = "Bu görsel topluluk kurallarına uymuyor, paylaşılamaz.";

    public static MediaModerationResult Allow() => new(true);
    public static MediaModerationResult Block(string label) => new(false, label);
}

/// <summary>
/// Yüklenen resim ve videoları (kapak/küçük resim üzerinden) çıplaklık, şiddet gibi uygunsuz içerik için denetler.
/// Gönderi veritabanına yazılmadan önce çağrılır. Sağlayıcı (yerel model ya da bulut servisi) bu arayüzün
/// arkasında değiştirilebilir; varsayılan uygulama her şeye izin verir.
/// </summary>
public interface IMediaModerator
{
    Task<MediaModerationResult> CheckAsync(PostMedia media, CancellationToken cancellationToken = default);
}
