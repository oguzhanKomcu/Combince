using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Combince.Modules.Posts.Infrastructure.Media;

public record VideoProbe(double DurationSeconds, int Width, int Height, string? VideoCodec);

/// <summary>
/// ffmpeg/ffprobe sarmalayıcısı. ffmpeg kurulu değilse servis yine çalışır, sadece video meta verisi ve kapak görseli üretilmez.
/// Yeniden kodlama (transcode) yapmıyoruz: pahalı ve yavaş. İstemci videoyu zaten sıkıştırıp gönderiyor.
/// Sunucu sadece "-c copy -movflags +faststart" ile moov atomunu başa taşır: video, dosyanın tamamı inmeden oynamaya başlar.
/// </summary>
public class VideoProcessor
{
    private readonly MediaOptions _options;
    private readonly ILogger<VideoProcessor> _logger;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    public VideoProcessor(IOptions<MediaOptions> options, ILogger<VideoProcessor> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public bool IsAvailable => !string.IsNullOrWhiteSpace(_options.FfmpegPath) && !string.IsNullOrWhiteSpace(_options.FfprobePath);

    public async Task<VideoProbe?> ProbeAsync(string path, CancellationToken ct)
    {
        if (!IsAvailable) return null;
        var (exit, stdout, _) = await RunAsync(_options.FfprobePath!,
            new[] { "-v", "error", "-select_streams", "v:0", "-show_entries", "stream=width,height,codec_name:stream_tags=rotate:stream_side_data=rotation:format=duration", "-of", "json", path }, ct);
        if (exit != 0 || string.IsNullOrWhiteSpace(stdout)) return null;

        try
        {
            using var doc = JsonDocument.Parse(stdout);
            var root = doc.RootElement;
            double duration = 0;
            if (root.TryGetProperty("format", out var fmt) && fmt.TryGetProperty("duration", out var d))
                double.TryParse(d.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out duration);

            int w = 0, h = 0; string? codec = null; int rotation = 0;
            if (root.TryGetProperty("streams", out var streams) && streams.GetArrayLength() > 0)
            {
                var s = streams[0];
                w = s.TryGetProperty("width", out var wv) ? wv.GetInt32() : 0;
                h = s.TryGetProperty("height", out var hv) ? hv.GetInt32() : 0;
                codec = s.TryGetProperty("codec_name", out var cv) ? cv.GetString() : null;
                if (s.TryGetProperty("tags", out var tags) && tags.TryGetProperty("rotate", out var rv))
                    int.TryParse(rv.GetString(), out rotation);
                if (s.TryGetProperty("side_data_list", out var sdl))
                    foreach (var sd in sdl.EnumerateArray())
                        if (sd.TryGetProperty("rotation", out var rot)) rotation = (int)rot.GetDouble();
            }
            // Telefonlar dikey videoyu 90° döndürme etiketiyle kaydeder: gerçek görünen boyutlar yer değiştirir.
            if (Math.Abs(rotation) % 180 == 90) (w, h) = (h, w);
            return new VideoProbe(duration, w, h, codec);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "ffprobe çıktısı okunamadı");
            return null;
        }
    }

    /// <summary>Videoyu yeniden kodlamadan "faststart" düzenine getirir. Başarısız olursa false döner (orijinal dosya kullanılır).</summary>
    public async Task<bool> RemuxFaststartAsync(string input, string output, CancellationToken ct)
    {
        if (!IsAvailable) return false;
        var (exit, _, err) = await RunAsync(_options.FfmpegPath!,
            new[] { "-y", "-v", "error", "-i", input, "-map", "0:v:0", "-map", "0:a:0?", "-c", "copy", "-movflags", "+faststart", output }, ct);
        if (exit != 0) _logger.LogWarning("ffmpeg faststart başarısız: {Error}", err);
        return exit == 0 && File.Exists(output);
    }

    /// <summary>Videonun kısa bir anından JPEG kapak görseli çıkarır.</summary>
    public Task<byte[]?> ExtractPosterAsync(string input, double durationSeconds, CancellationToken ct) =>
        ExtractFrameAsync(input, durationSeconds > 1.5 ? 0.5 : 0.0, ct);

    /// <summary>Videonun verilen saniyesindeki kareyi JPEG olarak çıkarır; ffmpeg yoksa ya da başarısızsa null.</summary>
    public async Task<byte[]?> ExtractFrameAsync(string input, double at, CancellationToken ct)
    {
        if (!IsAvailable) return null;
        var output = Path.Combine(Path.GetTempPath(), $"poster_{Guid.NewGuid():N}.jpg");
        try
        {
            var (exit, _, err) = await RunAsync(_options.FfmpegPath!,
                new[] { "-y", "-v", "error", "-ss", at.ToString(CultureInfo.InvariantCulture), "-i", input, "-frames:v", "1", "-q:v", "3", output }, ct);
            if (exit != 0 || !File.Exists(output))
            {
                _logger.LogWarning("Video karesi çıkarılamadı: {Error}", err);
                return null;
            }
            return await File.ReadAllBytesAsync(output, ct);
        }
        finally
        {
            try { if (File.Exists(output)) File.Delete(output); } catch { /* geçici dosya */ }
        }
    }

    private async Task<(int exit, string stdout, string stderr)> RunAsync(string exe, IEnumerable<string> args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        try
        {
            using var process = Process.Start(psi);
            if (process == null) return (-1, "", "process start failed");

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(Timeout);
            var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);
            try
            {
                await process.WaitForExitAsync(timeoutCts.Token);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(true); } catch { }
                throw;
            }
            return (process.ExitCode, await stdoutTask, await stderrTask);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            // ffmpeg kurulu değil
            _logger.LogWarning("ffmpeg/ffprobe bulunamadı ({Exe}): {Message}", exe, ex.Message);
            return (-1, "", ex.Message);
        }
    }
}
