using Combince.Modules.Social.Infrastructure.Persistence;
using Combince.Shared.Core.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Social.Infrastructure.Services;

public class SavedPostLookup : ISavedPostLookup
{
    private readonly SocialDbContext _context;
    public SavedPostLookup(SocialDbContext context) => _context = context;

    public async Task<IReadOnlySet<Guid>> GetSavedPostIdsAsync(Guid userId, IReadOnlyCollection<Guid> postIds, CancellationToken cancellationToken = default)
    {
        if (postIds.Count == 0) return new HashSet<Guid>();
        var ids = postIds.ToList();
        var saved = await _context.SavedPosts.AsNoTracking()
            .Where(s => s.UserId == userId && ids.Contains(s.PostId))
            .Select(s => s.PostId)
            .ToListAsync(cancellationToken);
        return saved.ToHashSet();
    }
}
