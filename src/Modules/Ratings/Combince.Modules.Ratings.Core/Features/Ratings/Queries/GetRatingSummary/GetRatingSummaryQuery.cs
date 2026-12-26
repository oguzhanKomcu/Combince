using Combince.Modules.Ratings.Core.Abstractions;
using Combince.Modules.Ratings.Core.Common;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Ratings.Core.Features.Ratings.Queries.GetRatingSummary;

/// <param name="Distribution">10 kova: [0] = 1.0–1.5 puan, … [9] = 10 puan. Puanlama ekranındaki dağılım grafiği için.</param>
public record RatingSummaryDto(Guid PostId, double AverageRating, int TotalVotes, int[] Distribution, double? MyScore);

public record GetRatingSummaryQuery(Guid PostId, Guid? ViewerId) : IRequest<Result<RatingSummaryDto>>;

public class GetRatingSummaryQueryHandler : IRequestHandler<GetRatingSummaryQuery, Result<RatingSummaryDto>>
{
    private readonly IRatingsDbContext _context;
    public GetRatingSummaryQueryHandler(IRatingsDbContext context) => _context = context;

    public async Task<Result<RatingSummaryDto>> Handle(GetRatingSummaryQuery request, CancellationToken cancellationToken)
    {
        // Tek sorgu: tam sayı kovalarına göre grupla
        var buckets = await _context.PostRatings.AsNoTracking()
            .Where(r => r.PostId == request.PostId)
            .GroupBy(r => (int)Math.Floor(r.Score))
            .Select(g => new { Bucket = g.Key, Count = g.Count(), Sum = g.Sum(r => r.Score) })
            .ToListAsync(cancellationToken);

        var distribution = new int[10];
        foreach (var b in buckets)
            distribution[Math.Clamp(b.Bucket, 1, 10) - 1] += b.Count;

        int total = buckets.Sum(b => b.Count);
        double avg = total > 0 ? Math.Round(buckets.Sum(b => b.Sum) / total, 1, MidpointRounding.AwayFromZero) : 0;

        double? myScore = null;
        if (request.ViewerId.HasValue)
        {
            myScore = await _context.PostRatings.AsNoTracking()
                .Where(r => r.PostId == request.PostId && r.UserId == request.ViewerId.Value)
                .Select(r => (double?)r.Score)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return Result<RatingSummaryDto>.Success(new RatingSummaryDto(request.PostId, avg, total, distribution, myScore));
    }
}
