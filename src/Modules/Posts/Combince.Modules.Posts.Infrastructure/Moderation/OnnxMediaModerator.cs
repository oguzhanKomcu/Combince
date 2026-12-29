using Combince.Modules.Posts.Core.Abstractions;
using Combince.Modules.Posts.Core.Entities;
using Combince.Modules.Posts.Infrastructure.Media;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Combince.Modules.Posts.Infrastructure.Moderation;

/// <summary>
/// Yerel çıplaklık modeliyle (<see cref="NsfwClassifier"/>) görsel denetimi. Sunucudan dışarı veri çıkmaz, ücretsizdir.
/// Resimde işlenmiş görsel; videoda kapak ve videonun içinden birkaç kare denetlenir (istemcinin gönderdiği kapak masum olabilir).
/// Model yüklenemez ya da çalışmazsa yükleme engellenmez (log'a yazılır): denetim çökmesi kullanıcıyı paylaşımdan alıkoymamalı.
/// </summary>
public sealed class OnnxMediaModerator : IMediaModerator, IDisposable
{
    private readonly MediaModerationOptions _options;
    private readonly string _mediaRoot;
    private readonly VideoProcessor _video;
    private readonly ILogger<OnnxMediaModerator> _logger;
    private readonly Lazy<NsfwClassifier?> _classifier;

    public OnnxMediaModerator(
        IOptions<MediaModerationOptions> options,
        IOptions<MediaOptions> mediaOptions,
        IWebHostEnvironment env,
        VideoProcessor video,
        ILogger<OnnxMediaModerator> logger)
    {
        _options = options.Value;
        _mediaRoot = Path.GetFullPath(LocalMediaService.ResolveRoot(mediaOptions.Value, env));
        _video = video;
        _logger = logger;
        _classifier = new Lazy<NsfwClassifier?>(LoadClassifier, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public async Task<MediaModerationResult> CheckAsync(PostMedia media, CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled) return MediaModerationResult.Allow();
        var classifier = _classifier.Value;
        if (classifier is null) return MediaModerationResult.Allow();

        float? worst = null;
        try
        {
            await foreach (var frame in FramesOf(media, cancellationToken))
            {
                var score = classifier.NsfwProbability(frame);
                if (score is null) continue;
                worst = Math.Max(worst ?? 0f, score.Value);
                // Kesin engel çıktıysa kalan kareleri işlemeye gerek yok
                if (worst >= _options.BlockThreshold) break;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Görsel denetimi başarısız oldu, medya {Key} denetimsiz geçti", media.MediaKey);
            return MediaModerationResult.Allow();
        }

        if (worst is null) return MediaModerationResult.Allow();

        var label = $"nsfw={worst.Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}";
        if (worst >= _options.BlockThreshold)
        {
            _logger.LogInformation("Görsel engellendi ({Score}): {Key}", label, media.MediaKey);
            return MediaModerationResult.Block(label);
        }
        if (worst >= _options.ReviewThreshold)
        {
            _logger.LogInformation("Görsel incelemeye düştü ({Score}): {Key}", label, media.MediaKey);
            return MediaModerationResult.Review(label);
        }
        return MediaModerationResult.Allow();
    }

    /// <summary>Denetlenecek görseller: resimde kendisi; videoda kapak + videonun %20…%80'inden eşit aralıklı kareler.</summary>
    private async IAsyncEnumerable<byte[]> FramesOf(PostMedia media,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        if (!media.IsVideo)
        {
            var image = await ReadAsync(media.MediaKey, ct);
            if (image != null) yield return image;
            yield break;
        }

        if (media.ThumbnailKey != null)
        {
            var poster = await ReadAsync(media.ThumbnailKey, ct);
            if (poster != null) yield return poster;
        }

        var videoPath = PathFor(media.MediaKey);
        var duration = media.DurationSeconds ?? 0;
        if (videoPath is null || duration <= 0 || _options.VideoFrames <= 0) yield break;

        for (int i = 0; i < _options.VideoFrames; i++)
        {
            double fraction = _options.VideoFrames == 1 ? 0.5 : 0.2 + 0.6 * i / (_options.VideoFrames - 1);
            var frame = await _video.ExtractFrameAsync(videoPath, duration * fraction, ct);
            if (frame != null) yield return frame;
        }
    }

    private async Task<byte[]?> ReadAsync(string key, CancellationToken ct)
    {
        var path = PathFor(key);
        return path != null && File.Exists(path) ? await File.ReadAllBytesAsync(path, ct) : null;
    }

    private string? PathFor(string key)
    {
        var full = Path.GetFullPath(Path.Combine(_mediaRoot, key.Replace('/', Path.DirectorySeparatorChar)));
        return full.StartsWith(_mediaRoot, StringComparison.OrdinalIgnoreCase) ? full : null;
    }

    private NsfwClassifier? LoadClassifier()
    {
        var path = Path.IsPathRooted(_options.ModelPath)
            ? _options.ModelPath
            : Path.Combine(AppContext.BaseDirectory, _options.ModelPath);
        if (!File.Exists(path))
        {
            _logger.LogWarning("Çıplaklık modeli bulunamadı ({Path}); görsel denetimi kapalı", path);
            return null;
        }
        try
        {
            return new NsfwClassifier(path);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Çıplaklık modeli yüklenemedi ({Path}); görsel denetimi kapalı", path);
            return null;
        }
    }

    public void Dispose()
    {
        if (_classifier.IsValueCreated) _classifier.Value?.Dispose();
    }
}
