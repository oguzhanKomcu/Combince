using Combince.Modules.Users.Infrastructure.Persistence;
using Combince.Shared.Core.Events.Modules.PostRating;
using Combince.Shared.Messaging;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Users.Infrastructure.Messaging.Consumers;

/// <summary>Profil skorunu günceller. Sırasız gelen eski bir hesap, daha yeni olanın üstüne yazılmaz.</summary>
public class UserRatingUpdatedConsumer : IConsumer<UserRatingUpdatedIntegrationEvent>
{
    private readonly UsersDbContext _db;
    public UserRatingUpdatedConsumer(UsersDbContext db) => _db = db;

    public Task Consume(ConsumeContext<UserRatingUpdatedIntegrationEvent> context) =>
        Inbox.ProcessOnceAsync(_db, context, this, ct =>
        {
            var m = context.Message;
            var computedAt = m.ComputedAt == default ? DateTime.UtcNow : m.ComputedAt;
            return _db.Users
                .Where(u => u.Id == m.UserId && (u.UserScoreUpdatedAt == null || u.UserScoreUpdatedAt < computedAt))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(u => u.UserScore, m.GlobalScore)
                    .SetProperty(u => u.UserScoreUpdatedAt, computedAt), ct);
        });
}
