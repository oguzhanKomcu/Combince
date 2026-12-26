using Combince.Modules.Social.Core.Entities;
using Combince.Modules.Social.Core.Features.Follows.Commands.FollowUser;
using Combince.Modules.Social.Infrastructure.Persistence;
using Combince.Shared.Core.Events.Modules.Follow;
using Combince.Shared.Core.Events.Modules.Interactions;
using Combince.Shared.Core.Events.Modules.Post;
using Combince.Shared.Messaging;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Social.Infrastructure.Consumers;

/// <summary>
/// Etkileşim olaylarından bildirim üretir/kaldırır. Kurallar <see cref="Notification"/> sınıfında yazılıdır.
/// Puan, yorum, beğeni ve takip kodları bildirimden habersizdir; yeni bir bildirim türü eklemek için
/// sadece buraya yeni bir olay tüketicisi eklenir (Instagram'daki "activity feed" servisinin karşılığı).
/// </summary>
public class NotificationConsumer :
    IConsumer<PostRatedIntegrationEvent>,
    IConsumer<PostRatingRemovedIntegrationEvent>,
    IConsumer<CommentCreatedIntegrationEvent>,
    IConsumer<CommentDeletedIntegrationEvent>,
    IConsumer<CommentLikedIntegrationEvent>,
    IConsumer<CommentUnlikedIntegrationEvent>,
    IConsumer<UserFollowedIntegrationEvent>,
    IConsumer<UserUnfollowedIntegrationEvent>,
    IConsumer<PostDeletedIntegrationEvent>
{
    private readonly SocialDbContext _db;
    public NotificationConsumer(SocialDbContext db) => _db = db;

    public Task Consume(ConsumeContext<PostRatedIntegrationEvent> context) =>
        Inbox.ProcessOnceAsync(_db, context, this, async ct =>
        {
            var m = context.Message;
            if (m.PostOwnerId == m.UserId) return; // kural 1

            var existing = await FindAsync(m.PostOwnerId, m.UserId, NotificationType.PostRated, m.PostId, ct);
            if (existing == null)
                _db.Notifications.Add(new Notification(m.PostOwnerId, m.UserId, NotificationType.PostRated, m.PostId,
                    postId: m.PostId, score: m.Score, createdAt: m.OccurredAt));
            else if (m.PreviousScore == null)
                existing.Renew(m.Score, null, m.OccurredAt);   // geri çekip yeniden puanladı
            else
                existing.UpdateScore(m.Score);                  // kural 4: sadece puanı değiştirdi
        });

    public Task Consume(ConsumeContext<PostRatingRemovedIntegrationEvent> context) =>
        Inbox.ProcessOnceAsync(_db, context, this, ct =>
            _db.Notifications
                .Where(n => n.ActorId == context.Message.UserId && n.Type == NotificationType.PostRated && n.TargetId == context.Message.PostId)
                .ExecuteDeleteAsync(ct));

    public Task Consume(ConsumeContext<CommentCreatedIntegrationEvent> context) =>
        Inbox.ProcessOnceAsync(_db, context, this, async ct =>
        {
            var m = context.Message;
            Guid? notified = null;

            // Kural 5: yanıtlanan yorumun yazarı "yanıt" bildirimi alır
            if (m.ParentAuthorId is { } parentAuthor && parentAuthor != m.AuthorId)
            {
                await AddOnceAsync(new Notification(parentAuthor, m.AuthorId, NotificationType.CommentReplied, m.CommentId,
                    postId: m.PostId, commentId: m.CommentId, preview: m.Preview, createdAt: m.OccurredAt), ct);
                notified = parentAuthor;
            }

            // Kombin sahibi "yorum" bildirimi alır (kendi yorumu değilse ve az önce yanıt bildirimi almadıysa)
            if (m.PostOwnerId != m.AuthorId && m.PostOwnerId != notified)
            {
                await AddOnceAsync(new Notification(m.PostOwnerId, m.AuthorId, NotificationType.PostCommented, m.CommentId,
                    postId: m.PostId, commentId: m.CommentId, preview: m.Preview, createdAt: m.OccurredAt), ct);
            }
        });

    public Task Consume(ConsumeContext<CommentDeletedIntegrationEvent> context)
    {
        var ids = context.Message.RemovedCommentIds.ToList();
        return Inbox.ProcessOnceAsync(_db, context, this, ct =>
            _db.Notifications.Where(n => n.CommentId != null && ids.Contains(n.CommentId.Value)).ExecuteDeleteAsync(ct));
    }

    public Task Consume(ConsumeContext<CommentLikedIntegrationEvent> context) =>
        Inbox.ProcessOnceAsync(_db, context, this, async ct =>
        {
            var m = context.Message;
            if (m.CommentAuthorId == m.UserId) return; // kural 1

            var existing = await FindAsync(m.CommentAuthorId, m.UserId, NotificationType.CommentLiked, m.CommentId, ct);
            if (existing == null)
                _db.Notifications.Add(new Notification(m.CommentAuthorId, m.UserId, NotificationType.CommentLiked, m.CommentId,
                    postId: m.PostId, commentId: m.CommentId, createdAt: m.OccurredAt));
            else
                existing.Renew(null, null, m.OccurredAt);
        });

    public Task Consume(ConsumeContext<CommentUnlikedIntegrationEvent> context) =>
        Inbox.ProcessOnceAsync(_db, context, this, ct =>
            _db.Notifications
                .Where(n => n.ActorId == context.Message.UserId && n.Type == NotificationType.CommentLiked && n.TargetId == context.Message.CommentId)
                .ExecuteDeleteAsync(ct));

    public Task Consume(ConsumeContext<UserFollowedIntegrationEvent> context) =>
        Inbox.ProcessOnceAsync(_db, context, this, async ct =>
        {
            var m = context.Message;
            var existing = await FindAsync(m.FollowingId, m.FollowerId, NotificationType.NewFollower, Guid.Empty, ct);
            if (existing == null)
                _db.Notifications.Add(new Notification(m.FollowingId, m.FollowerId, NotificationType.NewFollower, Guid.Empty, createdAt: m.FollowedAt));
            else
                existing.Renew(null, null, m.FollowedAt);
        });

    public Task Consume(ConsumeContext<UserUnfollowedIntegrationEvent> context) =>
        Inbox.ProcessOnceAsync(_db, context, this, ct =>
            _db.Notifications
                .Where(n => n.RecipientId == context.Message.FollowingId && n.ActorId == context.Message.FollowerId && n.Type == NotificationType.NewFollower)
                .ExecuteDeleteAsync(ct));

    public Task Consume(ConsumeContext<PostDeletedIntegrationEvent> context) =>
        Inbox.ProcessOnceAsync(_db, context, this, ct =>
            _db.Notifications.Where(n => n.PostId == context.Message.PostId).ExecuteDeleteAsync(ct));

    private Task<Notification?> FindAsync(Guid recipient, Guid actor, NotificationType type, Guid target, CancellationToken ct) =>
        _db.Notifications.FirstOrDefaultAsync(n => n.RecipientId == recipient && n.ActorId == actor && n.Type == type && n.TargetId == target, ct);

    private async Task AddOnceAsync(Notification notification, CancellationToken ct)
    {
        if (await FindAsync(notification.RecipientId, notification.ActorId, notification.Type, notification.TargetId, ct) == null)
            _db.Notifications.Add(notification);
    }
}

/// <summary>
/// Bildirimler tek sırayla işlenir: "beğendi" ve hemen ardından "beğeniyi kaldırdı" olayları yer değiştirirse
/// silinmiş bir beğeninin bildirimi kalırdı. Sayaçlar ise paralel işlenir (atomik/yeniden hesap oldukları için sıra önemsiz).
/// </summary>
public class NotificationConsumerDefinition : ConsumerDefinition<NotificationConsumer>
{
    public NotificationConsumerDefinition() => ConcurrentMessageLimit = 1;
}
