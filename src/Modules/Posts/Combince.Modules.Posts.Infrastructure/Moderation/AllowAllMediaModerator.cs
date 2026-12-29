using Combince.Modules.Posts.Core.Abstractions;
using Combince.Modules.Posts.Core.Entities;

namespace Combince.Modules.Posts.Infrastructure.Moderation;

/// <summary>
/// Görsel denetim sağlayıcısı seçilene kadar kullanılan yer tutucu: her medyaya izin verir.
/// Uygunsuz görseller bu aşamada kullanıcı şikayetleriyle (otomatik gizleme) yakalanır.
/// </summary>
public sealed class AllowAllMediaModerator : IMediaModerator
{
    public Task<MediaModerationResult> CheckAsync(PostMedia media, CancellationToken cancellationToken = default) =>
        Task.FromResult(MediaModerationResult.Allow());
}
