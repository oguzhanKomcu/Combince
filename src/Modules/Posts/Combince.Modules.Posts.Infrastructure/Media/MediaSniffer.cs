using System.Text;

namespace Combince.Modules.Posts.Infrastructure.Media;

public enum SniffedMediaKind
{
    Unknown,
    Jpeg,
    Png,
    Webp,
    Heic,
    Mp4,      // MP4 / M4V / 3GP
    QuickTime // MOV
}

/// <summary>
/// Dosya türünü uzantıya veya Content-Type başlığına değil, dosyanın ilk baytlarındaki imzaya (magic bytes) bakarak belirler.
/// Uzantısı .jpg yapılmış bir .exe gibi sahte dosyaları bu sayede reddederiz.
/// </summary>
public static class MediaSniffer
{
    public const int HeaderLength = 32;

    public static SniffedMediaKind Detect(ReadOnlySpan<byte> h)
    {
        if (h.Length >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF)
            return SniffedMediaKind.Jpeg;

        if (h.Length >= 8 && h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47
            && h[4] == 0x0D && h[5] == 0x0A && h[6] == 0x1A && h[7] == 0x0A)
            return SniffedMediaKind.Png;

        if (h.Length >= 12 && Ascii(h, 0, 4) == "RIFF" && Ascii(h, 8, 4) == "WEBP")
            return SniffedMediaKind.Webp;

        // ISO BMFF: [4 bayt kutu boyutu]["ftyp"][4 bayt marka]
        if (h.Length >= 12 && Ascii(h, 4, 4) == "ftyp")
        {
            var brand = Ascii(h, 8, 4);
            switch (brand)
            {
                case "heic": case "heix": case "hevc": case "hevx": case "mif1": case "msf1": case "avif":
                    return SniffedMediaKind.Heic;
                case "qt  ":
                    return SniffedMediaKind.QuickTime;
                case "isom": case "iso2": case "iso4": case "iso5": case "iso6": case "mp41": case "mp42":
                case "avc1": case "M4V ": case "M4VP": case "MSNV": case "3gp4": case "3gp5": case "3gp6":
                case "3g2a": case "dash": case "mmp4": case "f4v ":
                    return SniffedMediaKind.Mp4;
            }
        }

        return SniffedMediaKind.Unknown;
    }

    public static bool IsImage(SniffedMediaKind k) =>
        k is SniffedMediaKind.Jpeg or SniffedMediaKind.Png or SniffedMediaKind.Webp or SniffedMediaKind.Heic;

    public static bool IsVideo(SniffedMediaKind k) =>
        k is SniffedMediaKind.Mp4 or SniffedMediaKind.QuickTime;

    private static string Ascii(ReadOnlySpan<byte> h, int start, int len) =>
        Encoding.ASCII.GetString(h.Slice(start, len));
}
