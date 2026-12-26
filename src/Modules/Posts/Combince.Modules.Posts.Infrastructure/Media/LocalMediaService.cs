using Combince.Modules.Posts.Core.Abstractions;
using Combince.Modules.Posts.Core.Entities;
using Combince.Shared.Core.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Combince.Modules.Posts.Infrastructure.Media;

/// <summary>
/// Yerel diske yazan medya servisi. Dosya adları GUID olduğu için içerik asla değişmez:
/// statik dosyalar 1 yıl "immutable" önbelleklenir; ileride CDN/S3'e geçmek için sadece bu sınıf değiştirilir.
///
/// Klasör yapısı: {Root}/posts/{yyyy}/{MM}/{guid}.webp | {guid}_t.webp | {guid}.mp4
/// </summary>
public class LocalMediaService : IMediaService
{
    private readonly string _root;
    private readonly VideoProcessor _video;
    private readonly ILogger<LocalMediaService> _logger;

    public LocalMediaService(IOptions<MediaOptions> options, IWebHostEnvironment env, VideoProcessor video, ILogger<LocalMediaService> logger)
    {
        _root = ResolveRoot(options.Value, env);
        _video = video;
        _logger = logger;
    }

    public static string ResolveRoot(MediaOptions options, IWebHostEnvironment env) =>
        string.IsNullOrWhiteSpace(options.RootPath)
            ? Path.Combine(env.ContentRootPath, "wwwroot", "media")
            : Path.GetFullPath(options.RootPath);

    public async Task<PostMedia> ProcessAndStoreAsync(MediaUpload file, MediaUpload? poster, CancellationToken ct = default)
    {
        if (file.Length <= 0)
            throw new MediaValidationException("Media:FileRequired", "Bir resim veya video seçmelisin.");

        var header = new byte[MediaSniffer.HeaderLength];
        var buffered = await BufferHeaderAsync(file.Content, header, ct);
        var kind = MediaSniffer.Detect(header.AsSpan(0, buffered.headerRead));

        if (MediaSniffer.IsImage(kind))
        {
            if (file.Length > BusinessRules.Media.ImageMaxBytes)
                throw new MediaValidationException("Media:ImageTooLarge", "Resim en fazla 15 MB olabilir.", 413);
            return await StoreImageAsync(buffered.stream, ct);
        }

        if (MediaSniffer.IsVideo(kind))
        {
            if (file.Length > BusinessRules.Media.VideoMaxBytes)
                throw new MediaValidationException("Media:VideoTooLarge", "Video en fazla 100 MB olabilir.", 413);
            return await StoreVideoAsync(buffered.stream, poster, ct);
        }

        throw new MediaValidationException("Media:UnsupportedType",
            "Desteklenmeyen dosya türü. JPEG, PNG, WebP resim veya MP4/MOV video yükleyebilirsin.", 415);
    }

    private async Task<PostMedia> StoreImageAsync(Stream content, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        await content.CopyToAsync(ms, ct);
        var processed = await Task.Run(() => ImageProcessor.Process(ms.ToArray()), ct);

        var (folder, id) = NewSlot();
        var displayKey = $"{folder}/{id}.webp";
        var thumbKey = $"{folder}/{id}_t.webp";
        await WriteAtomicAsync(displayKey, processed.Display, ct);
        await WriteAtomicAsync(thumbKey, processed.Thumbnail, ct);

        return new PostMedia(displayKey, thumbKey, false, processed.Width, processed.Height, processed.PlaceholderColor, null);
    }

    private async Task<PostMedia> StoreVideoAsync(Stream content, MediaUpload? poster, CancellationToken ct)
    {
        var (folder, id) = NewSlot();
        var videoKey = $"{folder}/{id}.mp4";
        var finalPath = PathFor(videoKey);
        var tempIn = Path.Combine(Path.GetTempPath(), $"up_{id}.tmp");
        var tempOut = Path.Combine(Path.GetTempPath(), $"fs_{id}.mp4");

        try
        {
            await using (var fs = new FileStream(tempIn, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                await content.CopyToAsync(fs, ct);

            var probe = await _video.ProbeAsync(tempIn, ct);
            if (probe != null)
            {
                if (probe.Width == 0 || probe.Height == 0)
                    throw new MediaValidationException("Media:CorruptVideo", "Video okunamadı. Dosya bozuk olabilir.", 415);
                if (probe.DurationSeconds > BusinessRules.Media.VideoMaxSeconds + 0.5)
                    throw new MediaValidationException("Media:VideoTooLong", $"Video en fazla {BusinessRules.Media.VideoMaxSeconds} saniye olabilir.");
                if (probe.DurationSeconds > 0 && probe.DurationSeconds < BusinessRules.Media.VideoMinSeconds)
                    throw new MediaValidationException("Media:VideoTooShort", "Video en az 1 saniye olmalı.");
            }

            var source = await _video.RemuxFaststartAsync(tempIn, tempOut, ct) ? tempOut : tempIn;
            Directory.CreateDirectory(Path.GetDirectoryName(finalPath)!);
            File.Move(source, finalPath, overwrite: true);

            // Kapak: önce istemcinin gönderdiği, yoksa ffmpeg ile çıkarılan kare
            byte[]? posterBytes = null;
            if (poster is { Length: > 0 } && poster.Length <= BusinessRules.Media.ImageMaxBytes)
            {
                using var pms = new MemoryStream();
                await poster.Content.CopyToAsync(pms, ct);
                posterBytes = pms.ToArray();
            }
            posterBytes ??= await _video.ExtractPosterAsync(finalPath, probe?.DurationSeconds ?? 0, ct);

            string? thumbKey = null, color = null;
            int w = probe?.Width ?? 0, h = probe?.Height ?? 0;
            if (posterBytes != null)
            {
                try
                {
                    var img = ImageProcessor.Process(posterBytes, enforceRules: false);
                    thumbKey = $"{folder}/{id}_t.webp";
                    await WriteAtomicAsync(thumbKey, img.Thumbnail, ct);
                    color = img.PlaceholderColor;
                    if (w == 0 || h == 0) { w = img.Width; h = img.Height; }
                }
                catch (MediaValidationException ex)
                {
                    _logger.LogWarning("Video kapağı işlenemedi: {Message}", ex.Message);
                }
            }

            return new PostMedia(videoKey, thumbKey, true, w, h, color,
                probe == null ? null : Math.Round(probe.DurationSeconds, 2));
        }
        catch
        {
            TryDelete(finalPath);
            throw;
        }
        finally
        {
            TryDelete(tempIn);
            TryDelete(tempOut);
        }
    }

    public Task DeleteAsync(PostMedia media, CancellationToken ct = default) =>
        DeleteKeysAsync(new[] { media.MediaKey, media.ThumbnailKey }, ct);

    public Task DeleteKeysAsync(IEnumerable<string?> keys, CancellationToken ct = default)
    {
        foreach (var key in keys)
        {
            if (string.IsNullOrWhiteSpace(key) || key.Contains("://")) continue;
            TryDelete(PathFor(key));
        }
        return Task.CompletedTask;
    }

    private static (string folder, string id) NewSlot()
    {
        var now = DateTime.UtcNow;
        return ($"posts/{now:yyyy}/{now:MM}", Guid.NewGuid().ToString("N"));
    }

    private string PathFor(string key)
    {
        var full = Path.GetFullPath(Path.Combine(_root, key.Replace('/', Path.DirectorySeparatorChar)));
        // Path traversal koruması
        if (!full.StartsWith(Path.GetFullPath(_root), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Geçersiz medya anahtarı.");
        return full;
    }

    private async Task WriteAtomicAsync(string key, byte[] bytes, CancellationToken ct)
    {
        var path = PathFor(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".part";
        await File.WriteAllBytesAsync(tmp, bytes, ct);
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>İlk baytları okuyup akışı başa sarar (sarılamıyorsa belleğe alır).</summary>
    private static async Task<(Stream stream, int headerRead)> BufferHeaderAsync(Stream input, byte[] header, CancellationToken ct)
    {
        if (input.CanSeek)
        {
            int read = await input.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct);
            input.Seek(0, SeekOrigin.Begin);
            return (input, read);
        }
        var ms = new MemoryStream();
        await input.CopyToAsync(ms, ct);
        ms.Position = 0;
        int r = await ms.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct);
        ms.Position = 0;
        return (ms, r);
    }

    private void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) { _logger.LogWarning(ex, "Dosya silinemedi: {Path}", path); }
    }
}
