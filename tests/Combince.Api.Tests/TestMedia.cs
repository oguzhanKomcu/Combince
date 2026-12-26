using System.Diagnostics;
using SkiaSharp;

namespace Combince.Api.Tests;

public static class TestMedia
{
    /// <summary>Gradyanlı test fotoğrafı üretir (JPEG/PNG).</summary>
    public static byte[] Image(int width, int height, SKEncodedImageFormat format = SKEncodedImageFormat.Jpeg)
    {
        using var bmp = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bmp))
        using (var paint = new SKPaint())
        {
            paint.Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(width, height),
                new[] { new SKColor(30, 120, 110), new SKColor(240, 170, 60) }, SKShaderTileMode.Clamp);
            canvas.DrawRect(0, 0, width, height, paint);
        }
        using var img = SKImage.FromBitmap(bmp);
        return img.Encode(format, 90).ToArray();
    }

    public static bool FfmpegAvailable()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("ffmpeg", "-version") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
            p!.WaitForExit(5000);
            return p.ExitCode == 0;
        }
        catch { return false; }
    }

    /// <summary>ffmpeg ile dikey (720x1280) test videosu üretir.</summary>
    public static byte[] Video(double seconds, int width = 360, int height = 640)
    {
        var path = Path.Combine(Path.GetTempPath(), $"tv_{Guid.NewGuid():N}.mp4");
        var psi = new ProcessStartInfo("ffmpeg") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
        foreach (var a in new[] { "-y", "-v", "error", "-f", "lavfi", "-i", $"testsrc=size={width}x{height}:rate=15", "-t", seconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
                     "-pix_fmt", "yuv420p", "-c:v", "libx264", "-preset", "ultrafast", path })
            psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        p.WaitForExit(120_000);
        var bytes = File.ReadAllBytes(path);
        File.Delete(path);
        return bytes;
    }
}
