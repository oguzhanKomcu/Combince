using Combince.Modules.Social.Core.Features.Follows.Commands.FollowUser;
using Combince.Modules.Users.Infrastructure.Persistence;
using Combince.Shared.Core.Events.Modules.Follow;
using Combince.Shared.Messaging;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Users.Infrastructure.Consumers;

/// <summary>
/// Takipçi/takip edilen sayaçları. Her değişiklik tek atomik UPDATE (Count = Count ± 1) ve Inbox ile bir kez uygulanır:
/// "oku, 1 ekle, yaz" yapılsaydı eşzamanlı takipler birbirini ezer, yeniden teslimler sayacı şişirirdi.
/// </summary>
public class UserFollowedConsumer :
    IConsumer<UserFollowedIntegrationEvent>,
    IConsumer<UserUnfollowedIntegrationEvent>
{
    private readonly UsersDbContext _db;
    public UserFollowedConsumer(UsersDbContext db) => _db = db;

    public Task Consume(ConsumeContext<UserFollowedIntegrationEvent> context) =>
        Inbox.ProcessOnceAsync(_db, context, this, async ct =>
        {
            var m = context.Message;
            await _db.Users.Where(u => u.Id == m.FollowerId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.FollowingCount, u => u.FollowingCount + 1), ct);
            await _db.Users.Where(u => u.Id == m.FollowingId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.FollowersCount, u => u.FollowersCount + 1), ct);
        });

    public Task Consume(ConsumeContext<UserUnfollowedIntegrationEvent> context) =>
        Inbox.ProcessOnceAsync(_db, context, this, async ct =>
        {
            var m = context.Message;
            await _db.Users.Where(u => u.Id == m.FollowerId && u.FollowingCount > 0)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.FollowingCount, u => u.FollowingCount - 1), ct);
            await _db.Users.Where(u => u.Id == m.FollowingId && u.FollowersCount > 0)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.FollowersCount, u => u.FollowersCount - 1), ct);
        });
}
