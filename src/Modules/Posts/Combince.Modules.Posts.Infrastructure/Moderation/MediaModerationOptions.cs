namespace Combince.Modules.Posts.Infrastructure.Moderation;

/// <summary>appsettings.json -> "MediaModeration" bölümü: yerel çıplaklık modelinin ayarları.</summary>
public class MediaModerationOptions
{
    public const string SectionName = "MediaModeration";

    /// <summary>Kapalıysa her medyaya izin verilir (yalnızca kullanıcı şikayetleri devrede kalır).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>ONNX model dosyası. Göreli yol uygulamanın çalıştığı klasöre göre çözülür.</summary>
    public string ModelPath { get; set; } = "ml/nsfw-vit-int8.onnx";

    /// <summary>Modelin müstehcenlik olasılığı bu değerin üstündeyse gönderi hiç yayınlanmaz.</summary>
    public float BlockThreshold { get; set; } = 0.9f;

    /// <summary>
    /// Skor bu değerle BlockThreshold arasındaysa gönderi yayınlanır ama moderatör kuyruğuna otomatik şikayet düşer.
    /// Model kararsız kaldığında masum kullanıcıyı engellememek için.
    /// </summary>
    public float ReviewThreshold { get; set; } = 0.6f;

    /// <summary>Videodan kapak dışında kaç kare çıkarılıp denetlenecek (videonun %20…%80 aralığına eşit dağıtılır).</summary>
    public int VideoFrames { get; set; } = 3;
}
