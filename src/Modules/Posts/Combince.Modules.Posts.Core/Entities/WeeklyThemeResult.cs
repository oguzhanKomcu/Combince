namespace Combince.Modules.Posts.Core.Entities;

/// <summary>
/// Biten bir haftalık temanın sonucu: haftada tek satır (PK = WeekStart), kazanan gönderi ve sahibi.
/// Kazananın rozeti bu satırdır; profil rozetleri UserId üzerinden okunur.
/// Satır bir kez yazılır ve değişmez: kazanan sonradan silse ya da puanlar oynasa bile rozet kalır.
/// Uygun gönderi yoksa (kimse en az oya ulaşmadıysa) WinnerPostId boş yazılır, hafta yine "kapanmış" olur.
/// </summary>
public class WeeklyThemeResult
{
    /// <summary>Haftanın başlangıcı (Pazartesi 00:00 Türkiye saati, UTC olarak).</summary>
    public DateTime WeekStart { get; private set; }
    public string Tag { get; private set; } = string.Empty;
    public Guid? WinnerPostId { get; private set; }
    public Guid? WinnerUserId { get; private set; }
    /// <summary>Kazanma anındaki görsel (gönderi silinse de rozet resmi kalsın).</summary>
    public string? WinnerThumbnailUrl { get; private set; }
    public double WinnerAverage { get; private set; }
    public int WinnerVotes { get; private set; }
    /// <summary>Temaya katılan (etiketi taşıyan) gönderi sayısı.</summary>
    public int EntryCount { get; private set; }
    public DateTime DecidedAt { get; private set; }

    private WeeklyThemeResult() { }

    public static WeeklyThemeResult NoWinner(DateTime weekStart, string tag, int entryCount) => new()
    {
        WeekStart = weekStart,
        Tag = tag,
        EntryCount = entryCount,
        DecidedAt = DateTime.UtcNow
    };

    public static WeeklyThemeResult Won(DateTime weekStart, string tag, Post winner, int entryCount) => new()
    {
        WeekStart = weekStart,
        Tag = tag,
        WinnerPostId = winner.Id,
        WinnerUserId = winner.UserId,
        WinnerThumbnailUrl = winner.ThumbnailUrl ?? winner.MediaUrl,
        WinnerAverage = Math.Round(winner.AverageRating, 2),
        WinnerVotes = winner.TotalVotes,
        EntryCount = entryCount,
        DecidedAt = DateTime.UtcNow
    };
}
