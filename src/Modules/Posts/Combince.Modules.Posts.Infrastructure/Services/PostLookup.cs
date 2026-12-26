using Combince.Modules.Posts.Infrastructure.Persistence;
using Combince.Shared.Core.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Posts.Infrastructure.Services;

public class PostLookup : IPostLookup
{
    private readonly PostsDbContext _context;
    public PostLookup(PostsDbContext context) => _context = context;

    public async Task<Guid?> GetActivePostOwnerAsync(Guid postId, CancellationToken cancellationToken = default)
    {
        // Global query filter (IsActive) sayesinde silinmiş postlar gelmez
        return await _context.Posts.AsNoTracking()
            .Where(p => p.Id == postId)
            .Select(p => (Guid?)p.UserId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetActivePostIdsByUserAsync(Guid userId, CancellationToken cancellationToken = default) =>
        await _context.Posts.AsNoTracking()
            .Where(p => p.UserId == userId)
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);
}
