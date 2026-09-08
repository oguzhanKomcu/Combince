using System.Linq;
using System.Threading.Tasks;
using Combince.Modules.Social.Core.Abstractions;
using Combince.Shared.Core.Events.Modules.Post;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Social.Infrastructure.Consumers;

public class PostDeletedSocialConsumer : IConsumer<PostDeletedIntegrationEvent>
{
    private readonly ISocialDbContext _context;

    public PostDeletedSocialConsumer(ISocialDbContext context)
    {
        _context = context;
    }

    public async Task Consume(ConsumeContext<PostDeletedIntegrationEvent> context)
    {
        var savedPosts = await _context.SavedPosts
            .Where(s => s.PostId == context.Message.PostId)
            .ToListAsync(context.CancellationToken);

        if (savedPosts.Count > 0)
        {
            foreach (var savedPost in savedPosts)
            {
                savedPost.SoftDelete();
            }

            await _context.SaveChangesAsync(context.CancellationToken);
        }
    }
}
