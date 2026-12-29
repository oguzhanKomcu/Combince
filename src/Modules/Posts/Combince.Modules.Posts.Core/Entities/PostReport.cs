namespace Combince.Modules.Posts.Core.Entities;

/// <summary>Şikayet sebebi. Sayısal değerler istemciyle sözleşmedir, değiştirme.</summary>
public enum ReportReason
{
    Spam = 0,
    Nudity = 1,
    Violence = 2,
    Harassment = 3,
    HateSpeech = 4,
    Other = 5
}

/// <summary>Moderatörün şikayetli gönderi için kararı.</summary>
public enum ReportDecision
{
    /// <summary>Gönderi kurallara uygun: gizlendiyse geri açılır.</summary>
    Kept = 0,
    /// <summary>Gönderi kaldırıldı (silindi).</summary>
    Removed = 1
}

/// <summary>
/// Bir kullanıcının bir gönderiyi şikayeti. (PostId, ReporterId) tekil: aynı kişi aynı gönderiyi bir kez şikayet eder,
/// böylece tek kişi sayaç şişirip gönderiyi gizletemez.
/// </summary>
public class PostReport
{
    public Guid Id { get; private set; }
    public Guid PostId { get; private set; }
    public Guid ReporterId { get; private set; }
    public ReportReason Reason { get; private set; }
    public string? Note { get; private set; }
    public DateTime CreatedAt { get; private set; }
    /// <summary>Moderatör karar verince dolar; boşsa şikayet bekliyor.</summary>
    public DateTime? ResolvedAt { get; private set; }
    public ReportDecision? Decision { get; private set; }

    private PostReport() { }

    public PostReport(Guid postId, Guid reporterId, ReportReason reason, string? note)
    {
        Id = Guid.NewGuid();
        PostId = postId;
        ReporterId = reporterId;
        Reason = reason;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        CreatedAt = DateTime.UtcNow;
    }

    public void Resolve(ReportDecision decision)
    {
        Decision = decision;
        ResolvedAt = DateTime.UtcNow;
    }
}
