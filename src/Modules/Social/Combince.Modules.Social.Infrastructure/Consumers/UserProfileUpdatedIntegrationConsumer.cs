using Combince.Modules.Social.Core.Abstractions;
using Combince.Shared.Core.Events.Modules.User;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Social.Infrastructure.Consumers;

/// <summary>Takipçi listeleri ve bildirimler için tutulan kullanıcı adı/fotoğraf kopyasını günceller (idempotent).</summary>
public class UserProfileUpdatedIntegrationConsumer : IConsumer<UserProfileUpdatedIntegrationEvent>
{
    private readonly ISocialDbContext _context;

    public UserProfileUpdatedIntegrationConsumer(ISocialDbContext context)
    {
        _context = context;
    }

    public async Task Consume(ConsumeContext<UserProfileUpdatedIntegrationEvent> context)
    {
        var message = context.Message;
        var user = await _context.SocialUsers.FirstOrDefaultAsync(u => u.UserId == message.UserId, context.CancellationToken);
        if (user == null) return;

        user.UpdateProfile(message.Username, message.ProfilePictureUrl ?? string.Empty);
        await _context.SaveChangesAsync(context.CancellationToken);
    }
}
