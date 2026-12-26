namespace Combince.Shared.Core.Events.Modules.Interactions;

// ─────────────────────────────────────────────────────────────────────────────
// ETKİLEŞİM OLAYLARI
// Kullanıcının eylemi (puan, yorum, beğeni) kendi modülünde senkron yazılır ve kullanıcıya hemen döner.
// Yan etkiler (post ortalaması, yorum sayacı, kullanıcı skoru, bildirim) bu olaylarla asenkron yapılır.
// Olaylar geçmiş zamanda adlandırılır: "oldu" bilgisidir, emir değildir. Tüketici reddedemez.
// Her olay, tüketicinin başka modüle sorgu atmadan iş yapabileceği kadar bilgi taşır.
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>Kullanıcı bir kombine ilk kez puan verdi (PreviousScore null) veya puanını değiştirdi.</summary>
public record PostRatedIntegrationEvent(
    Guid PostId,
    Guid PostOwnerId,
    Guid UserId,
    double Score,
    double? PreviousScore,
    DateTime OccurredAt);

/// <summary>Kullanıcı bir kombine verdiği puanı geri çekti.</summary>
public record PostRatingRemovedIntegrationEvent(
    Guid PostId,
    Guid UserId,
    DateTime OccurredAt);

/// <summary>Yeni yorum ya da yanıt yazıldı.</summary>
/// <param name="ParentAuthorId">Yanıt ise, yanıtlanan yorumun yazarı.</param>
/// <param name="Preview">Bildirimde gösterilecek kısa metin.</param>
public record CommentCreatedIntegrationEvent(
    Guid CommentId,
    Guid PostId,
    Guid PostOwnerId,
    Guid AuthorId,
    Guid? ParentCommentId,
    Guid? ParentAuthorId,
    string Preview,
    DateTime OccurredAt);

/// <summary>Yorum silindi. Silinen yanıtlar da dahil kaç aktif yorumun kalktığını taşır (sayaç için).</summary>
public record CommentDeletedIntegrationEvent(
    Guid CommentId,
    Guid PostId,
    IReadOnlyList<Guid> RemovedCommentIds,
    DateTime OccurredAt);

public record CommentLikedIntegrationEvent(
    Guid CommentId,
    Guid PostId,
    Guid CommentAuthorId,
    Guid UserId,
    DateTime OccurredAt);

public record CommentUnlikedIntegrationEvent(
    Guid CommentId,
    Guid PostId,
    Guid UserId,
    DateTime OccurredAt);
