using System.Linq;
using System.Threading.Tasks;
using Combince.Modules.Ratings.Core.Abstractions;
using Combince.Shared.Core.Events.Modules.Post;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Ratings.Infrastructure.Messaging.Consumers;

public class PostDeletedRatingsConsumer : IConsumer<PostDeletedIntegrationEvent>
{
    private readonly IRatingsDbContext _context;

    public PostDeletedRatingsConsumer(IRatingsDbContext context)
    {
        _context = context;
    }

    public async Task Consume(ConsumeContext<PostDeletedIntegrationEvent> context)
    {
        var ratings = await _context.PostRatings
            .Where(r => r.PostId == context.Message.PostId)
            .ToListAsync(context.CancellationToken);

        if (ratings.Count > 0)
        {
            foreach (var rating in ratings)
            {
                rating.SoftDelete();
            }

            await _context.SaveChangesAsync(context.CancellationToken);
        }
    }
}
