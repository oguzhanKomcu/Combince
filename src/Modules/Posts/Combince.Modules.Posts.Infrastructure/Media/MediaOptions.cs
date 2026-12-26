namespace Combince.Modules.Posts.Infrastructure.Media;

/// <summary>appsettings.json -> "Media" bölümü.</summary>
public class MediaOptions
{
    public const string SectionName = "Media";

    /// <summary>Dosyaların yazılacağı fiziksel klasör. Boşsa {ContentRoot}/wwwroot/media kullanılır.</summary>
    public string? RootPath { get; set; }

    /// <summary>İstemcilerin medyaya ulaşacağı kök adres (CDN kullanılırsa CDN adresi). Boşsa isteğin kendi adresi kullanılır.</summary>
    public string? PublicBaseUrl { get; set; }

    /// <summary>Statik dosyaların sunulduğu yol.</summary>
    public string RequestPath { get; set; } = "/media";

    /// <summary>ffmpeg çalıştırılabilir dosyası. PATH'te ise sadece "ffmpeg" yeterli. Boş bırakılırsa video işleme atlanır.</summary>
    public string? FfmpegPath { get; set; } = "ffmpeg";
    public string? FfprobePath { get; set; } = "ffprobe";
}
