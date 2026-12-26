namespace Combince.Modules.Social.Core.Entities;

public enum NotificationType
{
    /// <summary>Biri kombinine puan verdi.</summary>
    PostRated = 1,
    /// <summary>Biri kombinine yorum yaptı.</summary>
    PostCommented = 2,
    /// <summary>Biri yorumuna yanıt verdi.</summary>
    CommentReplied = 3,
    /// <summary>Biri yorumunu beğendi.</summary>
    CommentLiked = 4,
    /// <summary>Biri seni takip etmeye başladı.</summary>
    NewFollower = 5
}

/// <summary>
/// Etkinlik bildirimi. Tamamen olaylardan üretilir: puan/yorum/beğeni/takip kodu bildirimden habersizdir.
///
/// BİLDİRİM KURALLARI
///  1. Kullanıcı kendi eylemi için bildirim almaz (kendi yorumunu beğenmek, kendi kombinine yorum yapmak).
///  2. Aynı kişi aynı hedef için aynı türde tek bildirim üretir (RecipientId, ActorId, Type, TargetId tekil):
///     puanını 3 kez değiştiren kullanıcı 3 bildirim değil, güncellenen tek bildirim üretir.
///  3. Eylem geri alınırsa bildirim de kalkar (puan geri çekme, beğeniyi kaldırma, takipten çıkma, yorum/post silme).
///  4. Puan değişikliği bildirimi yeniden "okunmamış" yapmaz; sadece puanı günceller.
///  5. Yanıtta, yanıtlanan yorumun yazarı "yanıt", kombin sahibi (yazar değilse) "yorum" bildirimi alır; kimse iki kez almaz.
/// </summary>
public class Notification
{
    public Guid Id { get; private set; }
    public Guid RecipientId { get; private set; }
    public Guid ActorId { get; private set; }
    public NotificationType Type { get; private set; }
    /// <summary>Tekilleştirme hedefi: yorum bildirimlerinde CommentId, puanda PostId, takipte Guid.Empty.</summary>
    public Guid TargetId { get; private set; }
    public Guid? PostId { get; private set; }
    public Guid? CommentId { get; private set; }
    public double? Score { get; private set; }
    public string? Preview { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? ReadAt { get; private set; }

    private Notification() { }

    public Notification(Guid recipientId, Guid actorId, NotificationType type, Guid targetId,
        Guid? postId = null, Guid? commentId = null, double? score = null, string? preview = null, DateTime? createdAt = null)
    {
        Id = Guid.NewGuid();
        RecipientId = recipientId;
        ActorId = actorId;
        Type = type;
        TargetId = targetId;
        PostId = postId;
        CommentId = commentId;
        Score = score;
        Preview = preview;
        CreatedAt = createdAt ?? DateTime.UtcNow;
    }

    /// <summary>Geri alınıp tekrar yapılan eylem: bildirimi tazele ve okunmamış yap.</summary>
    public void Renew(double? score, string? preview, DateTime at)
    {
        Score = score;
        Preview = preview;
        CreatedAt = at;
        ReadAt = null;
    }

    public void UpdateScore(double score) => Score = score;

    public void MarkRead() => ReadAt ??= DateTime.UtcNow;
}
