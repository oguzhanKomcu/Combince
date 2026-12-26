using Combince.Modules.Posts.Core.Entities;
using Combince.Shared.Core.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Posts.Core.Features.Queries.Leaderboard;

/// <summary>
/// Sıralama ve haftalık temanın ortak puanlama kuralı (tek yerde, ikisi asla ayrışmaz).
/// Bayes ortalaması: (v·R + m·C) / (v + m). v = oy sayısı, R = ortalama, C = 5.5 (nötr), m = 5 (güven eşiği).
/// En az MinVotes oy şartı; eşitlikte daha çok oy, sonra daha erken paylaşan önde.
/// </summary>
public static class LeaderboardRanking
{
    public static async Task<List<(Guid Id, double Score)>> RankAsync(
        IQueryable<Post> posts, int limit, CancellationToken cancellationToken)
    {
        const double m = BusinessRules.Leaderboard.Confidence;
        const double prior = BusinessRules.Leaderboard.Prior;

        var rows = await posts
            .Where(p => p.TotalVotes >= BusinessRules.Leaderboard.MinVotes)
            .Select(p => new
            {
                p.Id,
                p.TotalVotes,
                p.CreatedAt,
                Score = (p.TotalVotes * p.AverageRating + m * prior) / (p.TotalVotes + m)
            })
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.TotalVotes)
            .ThenBy(x => x.CreatedAt)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return rows.Select(r => (r.Id, Math.Round(r.Score, 2))).ToList();
    }
}
