using System;
using System.Linq;
using System.Threading.Tasks;
using Combince.Modules.Posts.Core.Abstractions;
using Combince.Shared.Core.Events.Modules.PostRating;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Posts.Infrastructure.Messaging.Consumers;

public class PostRatingUpdatedConsumer : IConsumer<PostRatingUpdatedIntegrationEvent>
{
    private readonly IPostsDbContext _context;

    public PostRatingUpdatedConsumer(IPostsDbContext context)
    {
        _context = context;
    }

    public async Task Consume(ConsumeContext<PostRatingUpdatedIntegrationEvent> context)
    {
        var message = context.Message;

        var post = await _context.Posts
            .FirstOrDefaultAsync(p => p.Id == message.PostId, context.CancellationToken);

        if (post != null)
        {
            post.UpdateRatingSummary(message.AverageRating, message.TotalVotes);
            await _context.SaveChangesAsync(context.CancellationToken);

            // Post sahibinin oylanan tum aktif gonderilerini bul
            var authorPosts = await _context.Posts
                .Where(p => p.UserId == post.UserId && p.IsActive && p.TotalVotes > 0)
                .ToListAsync(context.CancellationToken);

            int totalUserVotes = authorPosts.Sum(p => p.TotalVotes);
            double globalUserScore = 0.0;
            if (totalUserVotes > 0)
            {
                double totalScoreSum = authorPosts.Sum(p => p.AverageRating * p.TotalVotes);
                globalUserScore = Math.Round(totalScoreSum / totalUserVotes, 1);
            }

            await context.Publish(new UserRatingUpdatedIntegrationEvent(
                post.UserId,
                globalUserScore,
                totalUserVotes
            ), context.CancellationToken);
        }
    }
}
