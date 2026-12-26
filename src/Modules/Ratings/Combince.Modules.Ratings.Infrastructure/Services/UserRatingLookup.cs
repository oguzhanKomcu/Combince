using Combince.Modules.Ratings.Infrastructure.Persistence;
using Combince.Shared.Core.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Ratings.Infrastructure.Services;

public class UserRatingLookup : IUserRatingLookup
{
    private readonly RatingsDbContext _context;
    public UserRatingLookup(RatingsDbContext context) => _context = context;

    public async Task<IReadOnlyDictionary<Guid, double>> GetUserScoresAsync(Guid userId, IReadOnlyCollection<Guid> postIds, CancellationToken cancellationToken = default)
    {
        if (postIds.Count == 0) return new Dictionary<Guid, double>();
        var ids = postIds.ToList();
        return await _context.PostRatings.AsNoTracking()
            .Where(r => r.UserId == userId && ids.Contains(r.PostId))
            .ToDictionaryAsync(r => r.PostId, r => r.Score, cancellationToken);
    }

    public async Task<int> CountDistinctRatersAsync(IReadOnlyCollection<Guid> postIds, CancellationToken cancellationToken = default)
    {
        if (postIds.Count == 0) return 0;
        var ids = postIds.ToList();
        return await _context.PostRatings.AsNoTracking()
            .Where(r => ids.Contains(r.PostId))
            .Select(r => r.UserId)
            .Distinct()
            .CountAsync(cancellationToken);
    }
}
