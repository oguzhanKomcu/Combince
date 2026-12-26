using Combince.Modules.PostComments.Infrastructure.Persistence;
using Combince.Shared.Core.Events.Modules.Interactions;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.PostComments.Infrastructure.Messaging.Consumers;

/// <summary>
/// Yorumun beğeni sayacını kaynaktan yeniden hesaplar: tek SQL ifadesi (UPDATE ... SET LikeCount = (SELECT COUNT(*) ...)).
/// Artırma yerine yeniden sayım kendiliğinden idempotenttir; tekrar veya sırasız gelen olay sonucu bozamaz.
/// </summary>
public class CommentLikeCounterConsumer :
    IConsumer<CommentLikedIntegrationEvent>,
    IConsumer<CommentUnlikedIntegrationEvent>
{
    private readonly PostCommentsDbContext _db;
    public CommentLikeCounterConsumer(PostCommentsDbContext db) => _db = db;

    public Task Consume(ConsumeContext<CommentLikedIntegrationEvent> context) => RecountAsync(context.Message.CommentId, context.CancellationToken);

    public Task Consume(ConsumeContext<CommentUnlikedIntegrationEvent> context) => RecountAsync(context.Message.CommentId, context.CancellationToken);

    private Task RecountAsync(Guid commentId, CancellationToken ct) =>
        _db.Comments.IgnoreQueryFilters()
            .Where(c => c.Id == commentId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.LikeCount,
                c => _db.CommentLikes.Count(l => l.CommentId == commentId && l.IsActive)), ct);
}
