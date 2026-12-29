using Combince.Modules.Posts.Core.Entities;

namespace Combince.Modules.Posts.Core.Abstractions;

/// <summary>
/// Görsel denetiminin sonucu. Allowed=false ise gönderi yayınlanmaz, dosyalar silinir.
/// NeedsReview=true ise gönderi yayınlanır ama moderatör kuyruğuna otomatik şikayet düşer (model kararsız).
/// </summary>
public record MediaModerationResult(bool Allowed, string? Label = null, bool NeedsReview = false)
{
    public const string ErrorCode = "MEDIA_BLOCKED";
    public const string BlockedMessage = "Bu görsel topluluk kurallarına uymuyor, paylaşılamaz.";

    public static MediaModerationResult Allow() => new(true);
    public static MediaModerationResult Block(string label) => new(false, label);
    public static MediaModerationResult Review(string label) => new(true, label, NeedsReview: true);

    /// <summary>Otomatik denetimin açtığı şikayetlerde şikayetçi olarak görünen sistem kimliği.</summary>
    public static readonly Guid SystemReporterId = Guid.Empty;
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
