using System.Linq;
using System.Threading.Tasks;
using Combince.Modules.PostComments.Core.Abstractions;
using Combince.Shared.Core.Events.Modules.Post;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.PostComments.Infrastructure.Messaging.Consumers;

public class PostDeletedConsumer : IConsumer<PostDeletedIntegrationEvent>
{
    private readonly IPostCommentsDbContext _context;

    public PostDeletedConsumer(IPostCommentsDbContext context)
    {
        _context = context;
    }

    public async Task Consume(ConsumeContext<PostDeletedIntegrationEvent> context)
    {
        var comments = await _context.Comments
            .Where(c => c.PostId == context.Message.PostId)
            .ToListAsync(context.CancellationToken);

        if (comments.Count > 0)
        {
            foreach (var comment in comments)
            {
                comment.SoftDelete();
            }

            var commentIds = comments.Select(c => c.Id).ToList();
            var likes = await _context.CommentLikes
                .Where(l => commentIds.Contains(l.CommentId))
                .ToListAsync(context.CancellationToken);

            foreach (var like in likes)
            {
                like.SoftDelete();
            }

            await _context.SaveChangesAsync(context.CancellationToken);
        }
    }
}
