using Combince.Modules.Ratings.Core.Features.Ratings.Commands.RatePost;
using Combince.Modules.Ratings.Infrastructure.Persistence;
using Combince.Shared.Core.Events.Modules.Interactions;
using Combince.Shared.Core.Events.Modules.PostRating;
using Combince.Shared.Core.Messaging;
using Combince.Shared.Messaging;
using MassTransit;

namespace Combince.Modules.Ratings.Infrastructure.Messaging.Consumers;

/// <summary>
/// Bir kombine oy verildiğinde/geri çekildiğinde ortalamayı yeniden hesaplar ve PostRatingUpdated yayınlar.
/// Ortalama "artı/eksi" ile değil, her seferinde kaynaktan hesaplanır: mesajlar sırasız veya tekrarlı gelse de sonuç doğrudur.
/// ComputedAt damgası, Posts modülünün eski bir hesabı yenisinin üstüne yazmasını engeller.
/// </summary>
public class PostRatingAggregateConsumer :
    IConsumer<PostRatedIntegrationEvent>,
    IConsumer<PostRatingRemovedIntegrationEvent>
{
    private readonly RatingsDbContext _db;
    public PostRatingAggregateConsumer(RatingsDbContext db) => _db = db;

    public Task Consume(ConsumeContext<PostRatedIntegrationEvent> context) => RecalculateAsync(context, context.Message.PostId);

    public Task Consume(ConsumeContext<PostRatingRemovedIntegrationEvent> context) => RecalculateAsync(context, context.Message.PostId);

    private Task RecalculateAsync<T>(ConsumeContext<T> context, Guid postId) where T : class =>
        Inbox.ProcessOnceAsync(_db, context, this, async ct =>
        {
            var computedAt = DateTime.UtcNow;
            var (avg, total) = await RatingAggregates.ComputeAsync(_db, postId, ct);
            _db.AddIntegrationEvent(new PostRatingUpdatedIntegrationEvent(postId, avg, total, computedAt));
        });
}
