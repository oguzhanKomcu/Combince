namespace Combince.Modules.Posts.Core.Entities;

/// <summary>Kombinin hedef kitlesi. Uygulama hem kadın hem erkek kullanıcılara hitap eder.</summary>
public enum PostAudience
{
    Unisex = 0,
    Women = 1,
    Men = 2
}

public class Post
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string Description { get; private set; } = string.Empty;

    /// <summary>
    /// Depolama anahtarı (ör: "posts/2026/12/abc.webp"). Eski kayıtlarda tam URL olabilir.
    /// Tam URL okuma anında IMediaUrlBuilder ile üretilir; böylece sunucu adresi değişse de veri bozulmaz.
    /// </summary>
    public string MediaUrl { get; private set; } = string.Empty;
    public string? ThumbnailUrl { get; private set; }
    public bool IsVideo { get; private set; }
    public int MediaWidth { get; private set; }
    public int MediaHeight { get; private set; }
    /// <summary>Görsel yüklenene kadar gösterilecek baskın renk (#RRGGBB).</summary>
    public string? PlaceholderColor { get; private set; }
    public double? DurationSeconds { get; private set; }
    public PostAudience Audience { get; private set; }

    public List<string> Tags { get; private set; } = new();
    public double AverageRating { get; private set; }
    public int TotalVotes { get; private set; }
    /// <summary>Ortalamanın hangi ana ait hesaptan geldiği. Sırasız gelen eski hesaplar bununla yok sayılır.</summary>
    public DateTime? RatingSummaryAt { get; private set; }
    /// <summary>
    /// Aktif yorum + yanıt sayısı. Feed'de her post için COUNT(*) atmamak için tutulan sayaç (denormalizasyon);
    /// PostComments modülünün CommentCreated/CommentDeleted olaylarıyla güncellenir.
    /// </summary>
    public int CommentCount { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime? DeletedAt { get; private set; }
    /// <summary>
    /// Şikayet eşiği aşılınca moderatör bakana kadar gizlenir: akışta, aramada, sıralamada görünmez,
    /// puan ve yorum alamaz (global filtre). Silinmiş sayılmaz; moderatör geri açabilir.
    /// </summary>
    public bool IsHidden { get; private set; }
    public DateTime? HiddenAt { get; private set; }

    private Post() { } // EF Core için

    public Post(
        Guid userId,
        string description,
        PostMedia media,
        List<string> tags,
        PostAudience audience = PostAudience.Unisex)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        Description = description ?? string.Empty;
        MediaUrl = media.MediaKey;
        ThumbnailUrl = media.ThumbnailKey;
        IsVideo = media.IsVideo;
        MediaWidth = media.Width;
        MediaHeight = media.Height;
        PlaceholderColor = media.PlaceholderColor;
        DurationSeconds = media.DurationSeconds;
        Audience = audience;
        Tags = tags ?? new List<string>();
        AverageRating = 0.0;
        TotalVotes = 0;
        CreatedAt = DateTime.UtcNow;
        IsActive = true;
    }

    public void UpdateRatingSummary(double averageRating, int totalVotes)
    {
        AverageRating = averageRating;
        TotalVotes = totalVotes;
    }

    public void UpdateDetails(string? newDescription, List<string>? tags, PostAudience? audience)
    {
        if (newDescription != null) Description = newDescription;
        if (tags != null) Tags = tags;
        if (audience.HasValue) Audience = audience.Value;
        UpdatedAt = DateTime.UtcNow;
    }

    public void UpdateDescription(string newDescription) => UpdateDetails(newDescription, null, null);

    public void Hide()
    {
        if (IsHidden) return;
        IsHidden = true;
        HiddenAt = DateTime.UtcNow;
    }

    public void Unhide()
    {
        IsHidden = false;
        HiddenAt = null;
    }

    public void SoftDelete()
    {
        IsActive = false;
        DeletedAt = DateTime.UtcNow;
    }
}

/// <summary>Medya işleme hattının çıktısı.</summary>
public record PostMedia(
    string MediaKey,
    string? ThumbnailKey,
    bool IsVideo,
    int Width,
    int Height,
    string? PlaceholderColor,
    double? DurationSeconds);
