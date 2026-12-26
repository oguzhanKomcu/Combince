using Combince.Modules.Posts.Infrastructure.Persistence;
using Combince.Shared.Core.Events.Modules.Interactions;
using Combince.Shared.Messaging;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Posts.Infrastructure.Messaging.Consumers;

/// <summary>
/// Postun yorum sayacını olaylarla günceller. Artırma/azaltma tek atomik SQL UPDATE'tir (CommentCount = CommentCount + 1):
/// aynı anda gelen yüzlerce yorum birbirinin sayımını ezmez. Inbox sayesinde aynı olay iki kez sayılmaz.
/// </summary>
public class PostCommentCounterConsumer :
    IConsumer<CommentCreatedIntegrationEvent>,
    IConsumer<CommentDeletedIntegrationEvent>
{
    private readonly PostsDbContext _db;
    public PostCommentCounterConsumer(PostsDbContext db) => _db = db;

    public Task Consume(ConsumeContext<CommentCreatedIntegrationEvent> context) =>
        Inbox.ProcessOnceAsync(_db, context, this, ct =>
            _db.Posts.IgnoreQueryFilters()
                .Where(p => p.Id == context.Message.PostId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.CommentCount, p => p.CommentCount + 1), ct));

    public Task Consume(ConsumeContext<CommentDeletedIntegrationEvent> context)
    {
        var removed = context.Message.RemovedCommentIds.Count;
        return Inbox.ProcessOnceAsync(_db, context, this, ct =>
            _db.Posts.IgnoreQueryFilters()
                .Where(p => p.Id == context.Message.PostId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.CommentCount,
                    p => p.CommentCount > removed ? p.CommentCount - removed : 0), ct));
    }
}
