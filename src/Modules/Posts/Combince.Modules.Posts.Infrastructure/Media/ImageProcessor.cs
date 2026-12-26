using Combince.Modules.Posts.Core.Abstractions;
using Combince.Shared.Core.Contracts;
using SkiaSharp;

namespace Combince.Modules.Posts.Infrastructure.Media;

public record ProcessedImage(byte[] Display, byte[] Thumbnail, int Width, int Height, string PlaceholderColor);

/// <summary>
/// SkiaSharp ile resim işleme:
/// - EXIF yönünü uygular (telefon fotoğrafları yan görünmesin)
/// - EXIF/GPS verisini atar (gizlilik: yeniden kodlama tüm meta veriyi siler)
/// - Gösterim (1440px) ve küçük resim (480px) sürümlerini WebP olarak üretir (JPEG'e göre ~%30 daha küçük)
/// - Yüklenirken gösterilecek baskın rengi hesaplar
/// </summary>
public static class ImageProcessor
{
    public static ProcessedImage Process(byte[] data, bool enforceRules = true)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(data))
            ?? throw new MediaValidationException("Media:UnsupportedImage", "Resim okunamadı veya bu format desteklenmiyor.", 415);

        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var decoded = new SKBitmap(info);
        var decodeResult = codec.GetPixels(info, decoded.GetPixels());
        if (decodeResult != SKCodecResult.Success && decodeResult != SKCodecResult.IncompleteInput)
            throw new MediaValidationException("Media:UnsupportedImage", "Resim okunamadı veya bu format desteklenmiyor.", 415);

        using var oriented = ApplyOrientation(decoded, codec.EncodedOrigin);

        int w = oriented.Width, h = oriented.Height;
        if (enforceRules)
        {
            if (Math.Min(w, h) < BusinessRules.Media.ImageMinEdge)
                throw new MediaValidationException("Media:ImageTooSmall",
                    $"Resim çok küçük. En kısa kenar en az {BusinessRules.Media.ImageMinEdge}px olmalı.");

            double ratio = (double)w / h;
            if (ratio < BusinessRules.Media.MinAspectRatio || ratio > BusinessRules.Media.MaxAspectRatio)
                throw new MediaValidationException("Media:InvalidAspectRatio",
                    "Resim oranı desteklenmiyor. 1:2 (dikey) ile 2:1 (yatay) arasında olmalı.");
        }

        var (displayBytes, dw, dh) = EncodeResized(oriented, BusinessRules.Media.DisplayMaxEdge, BusinessRules.Media.WebpQuality);
        var (thumbBytes, _, _) = EncodeResized(oriented, BusinessRules.Media.ThumbnailMaxEdge, BusinessRules.Media.ThumbnailWebpQuality);

        return new ProcessedImage(displayBytes, thumbBytes, dw, dh, DominantColor(oriented));
    }

    /// <summary>Profil fotoğrafı: EXIF yönü uygulanır, ortadan kare kırpılır, {size}px WebP olarak kodlanır (meta veri atılır).</summary>
    public static byte[] ProcessAvatar(byte[] data, int size)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(data))
            ?? throw new MediaValidationException("Media:UnsupportedImage", "Resim okunamadı veya bu format desteklenmiyor.", 415);

        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var decoded = new SKBitmap(info);
        var decodeResult = codec.GetPixels(info, decoded.GetPixels());
        if (decodeResult != SKCodecResult.Success && decodeResult != SKCodecResult.IncompleteInput)
            throw new MediaValidationException("Media:UnsupportedImage", "Resim okunamadı veya bu format desteklenmiyor.", 415);

        using var oriented = ApplyOrientation(decoded, codec.EncodedOrigin);
        int edge = Math.Min(oriented.Width, oriented.Height);
        int target = Math.Min(size, edge);
        var src = SKRectI.Create((oriented.Width - edge) / 2, (oriented.Height - edge) / 2, edge, edge);

        using var square = new SKBitmap(new SKImageInfo(target, target, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(square))
        using (var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true })
        {
            canvas.DrawBitmap(oriented, src, SKRect.Create(0, 0, target, target), paint);
        }

        using var image = SKImage.FromBitmap(square);
        using var encoded = image.Encode(SKEncodedImageFormat.Webp, BusinessRules.Media.WebpQuality)
            ?? image.Encode(SKEncodedImageFormat.Jpeg, BusinessRules.Media.WebpQuality);
        return encoded.ToArray();
    }

    private static (byte[] bytes, int width, int height) EncodeResized(SKBitmap source, int maxEdge, int quality)
    {
        double scale = Math.Min(1.0, (double)maxEdge / Math.Max(source.Width, source.Height));
        int tw = Math.Max(1, (int)Math.Round(source.Width * scale));
        int th = Math.Max(1, (int)Math.Round(source.Height * scale));

        SKBitmap target = source;
        SKBitmap? resized = null;
        if (scale < 1.0)
        {
            resized = source.Resize(new SKImageInfo(tw, th, SKColorType.Rgba8888, SKAlphaType.Premul),
                SKFilterQuality.High);
            target = resized ?? source;
        }

        try
        {
            using var image = SKImage.FromBitmap(target);
            using var encoded = image.Encode(SKEncodedImageFormat.Webp, quality)
                ?? image.Encode(SKEncodedImageFormat.Jpeg, quality);
            return (encoded.ToArray(), target.Width, target.Height);
        }
        finally
        {
            resized?.Dispose();
        }
    }

    private static SKBitmap ApplyOrientation(SKBitmap bitmap, SKEncodedOrigin origin)
    {
        if (origin == SKEncodedOrigin.TopLeft || origin == SKEncodedOrigin.Default)
            return bitmap.Copy();

        bool swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        int w = swap ? bitmap.Height : bitmap.Width;
        int h = swap ? bitmap.Width : bitmap.Height;

        var rotated = new SKBitmap(new SKImageInfo(w, h, bitmap.ColorType, bitmap.AlphaType));
        using var canvas = new SKCanvas(rotated);
        float W = bitmap.Width, H = bitmap.Height;
        // x' = sx*x + kx*y + tx ; y' = ky*x + sy*y + ty
        SKMatrix m = origin switch
        {
            SKEncodedOrigin.TopRight    => new SKMatrix(-1, 0, W, 0, 1, 0, 0, 0, 1),   // yatay ayna
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, W, 0, -1, H, 0, 0, 1),  // 180°
            SKEncodedOrigin.BottomLeft  => new SKMatrix(1, 0, 0, 0, -1, H, 0, 0, 1),   // dikey ayna
            SKEncodedOrigin.LeftTop     => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),    // transpoz
            SKEncodedOrigin.RightTop    => new SKMatrix(0, -1, H, 1, 0, 0, 0, 0, 1),   // 90° saat yönü
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, H, -1, 0, W, 0, 0, 1),  // transvers
            SKEncodedOrigin.LeftBottom  => new SKMatrix(0, 1, 0, -1, 0, W, 0, 0, 1),   // 270° saat yönü
            _ => SKMatrix.Identity
        };
        canvas.SetMatrix(m);
        canvas.DrawBitmap(bitmap, 0, 0);
        canvas.Flush();
        return rotated;
    }

    private static string DominantColor(SKBitmap bitmap)
    {
        using var tiny = bitmap.Resize(new SKImageInfo(1, 1, SKColorType.Rgba8888, SKAlphaType.Premul),
            SKFilterQuality.Medium);
        var c = tiny?.GetPixel(0, 0) ?? SKColors.LightGray;
        return $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}";
    }
}
