using Combince.Modules.Users.Infrastructure.Persistence;
using Combince.Shared.Core.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Users.Infrastructure.Services;

public class UserSummaryLookup : IUserSummaryLookup
{
    private readonly UsersDbContext _context;
    public UserSummaryLookup(UsersDbContext context) => _context = context;

    public async Task<IReadOnlyDictionary<Guid, UserSummary>> GetSummariesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default)
    {
        if (userIds.Count == 0) return new Dictionary<Guid, UserSummary>();
        var ids = userIds.Distinct().ToList();
        return await _context.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new UserSummary(u.Id, u.Username, u.FullName, u.ProfilePictureUrl))
            .ToDictionaryAsync(u => u.UserId, cancellationToken);
    }
}
