using Combince.Modules.PostComments.Infrastructure.Persistence;
using Combince.Shared.Core.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.PostComments.Infrastructure.Services;

public class CommentCountLookup : ICommentCountLookup
{
    private readonly PostCommentsDbContext _context;
    public CommentCountLookup(PostCommentsDbContext context) => _context = context;

    public async Task<IReadOnlyDictionary<Guid, int>> GetCommentCountsAsync(IReadOnlyCollection<Guid> postIds, CancellationToken cancellationToken = default)
    {
        if (postIds.Count == 0) return new Dictionary<Guid, int>();
        var ids = postIds.ToList();
        return await _context.Comments.AsNoTracking()
            .Where(c => ids.Contains(c.PostId))
            .GroupBy(c => c.PostId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);
    }
}
