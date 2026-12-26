using Combince.Modules.Posts.Core.Entities;
using Combince.Modules.Posts.Infrastructure.Persistence;
using Combince.Shared.Core.Events.Modules.PostRating;
using Combince.Shared.Core.Messaging;
using Combince.Shared.Messaging;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Posts.Infrastructure.Messaging.Consumers;

/// <summary>
/// Ratings modülünün hesapladığı ortalamayı posta yazar, sonra yazarın tüm kombinlerinden profil skorunu hesaplayıp
/// UserRatingUpdated olayını yayınlar.
/// </summary>
public class PostRatingUpdatedConsumer : IConsumer<PostRatingUpdatedIntegrationEvent>
{
    private readonly PostsDbContext _db;
    public PostRatingUpdatedConsumer(PostsDbContext db) => _db = db;

    public Task Consume(ConsumeContext<PostRatingUpdatedIntegrationEvent> context) =>
        Inbox.ProcessOnceAsync(_db, context, this, async ct =>
        {
            var m = context.Message;
            var computedAt = m.ComputedAt == default ? DateTime.UtcNow : m.ComputedAt;

            var authorId = await _db.Posts.IgnoreQueryFilters()
                .Where(p => p.Id == m.PostId).Select(p => (Guid?)p.UserId).FirstOrDefaultAsync(ct);
            if (authorId == null) return; // olmayan post

            // Aynı yazarın skorunu hesaplayan tüketiciler sırayla çalışır (bkz. ResourceLock): kilit UPDATE'ten ÖNCE alınır,
            // böylece sonraki tüketici öncekinin yazdığı ortalamayı mutlaka görür ve kilitler çapraz beklemeye girmez.
            await ResourceLock.AcquireAsync(_db, "user-score:" + authorId.Value, ct);

            // Tek atomik UPDATE: sadece daha yeni bir hesap eskisinin üstüne yazar (sırasız teslime karşı koruma).
            // Silinmiş postlar da güncellenir; geri alınırsa doğru değerle döner.
            var updated = await _db.Posts.IgnoreQueryFilters()
                .Where(p => p.Id == m.PostId && (p.RatingSummaryAt == null || p.RatingSummaryAt < computedAt))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.AverageRating, m.AverageRating)
                    .SetProperty(p => p.TotalVotes, m.TotalVotes)
                    .SetProperty(p => p.RatingSummaryAt, computedAt), ct);

            if (updated == 0) return; // daha yeni bir hesap zaten yazılmış

            // Profil skoru: yazarın aktif kombinlerinin oy ağırlıklı ortalaması (veritabanında hesaplanır)
            var agg = await _db.Posts
                .Where(p => p.UserId == authorId.Value && p.TotalVotes > 0)
                .GroupBy(p => p.UserId)
                .Select(g => new { Votes = g.Sum(p => p.TotalVotes), Weighted = g.Sum(p => p.AverageRating * p.TotalVotes) })
                .FirstOrDefaultAsync(ct);

            int totalVotes = agg?.Votes ?? 0;
            double score = totalVotes > 0 ? Math.Round(agg!.Weighted / totalVotes, 1, MidpointRounding.AwayFromZero) : 0;

            _db.AddIntegrationEvent(new UserRatingUpdatedIntegrationEvent(authorId.Value, score, totalVotes, DateTime.UtcNow));
        });
}
