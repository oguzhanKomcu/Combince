using System.Net;
using Combince.Modules.Ratings.Core.Abstractions;
using Combince.Modules.Ratings.Core.Common;
using Combince.Modules.Ratings.Core.Features.Ratings.Commands.RatePost;
using Combince.Shared.Core.Events.Modules.Interactions;
using Combince.Shared.Core.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Ratings.Core.Features.Ratings.Commands.RemoveRating;

/// <summary>Kullanıcının bir kombine verdiği oyu geri çeker. Oy yoksa da başarılı döner (idempotent).</summary>
public record RemoveRatingCommand(Guid PostId, Guid UserId) : IRequest<Result<RatingSuccessResponse>>;

public class RemoveRatingCommandHandler : IRequestHandler<RemoveRatingCommand, Result<RatingSuccessResponse>>
{
    private readonly IRatingsDbContext _context;

    public RemoveRatingCommandHandler(IRatingsDbContext context) => _context = context;

    public async Task<Result<RatingSuccessResponse>> Handle(RemoveRatingCommand request, CancellationToken cancellationToken)
    {
        if (request.PostId == Guid.Empty)
            return Result<RatingSuccessResponse>.Failure("Kombin kimliği zorunludur.", HttpStatusCode.BadRequest);

        var rating = await _context.PostRatings
            .FirstOrDefaultAsync(r => r.PostId == request.PostId && r.UserId == request.UserId, cancellationToken);

        if (rating != null)
        {
            rating.SoftDelete();
            _context.AddIntegrationEvent(new PostRatingRemovedIntegrationEvent(request.PostId, request.UserId, DateTime.UtcNow));
            await _context.SaveChangesAsync(cancellationToken);
        }

        var (avg, total) = await RatingAggregates.ComputeAsync(_context, request.PostId, cancellationToken);
        return Result<RatingSuccessResponse>.Success(new RatingSuccessResponse("Puanın geri çekildi.", true)
        {
            AverageRating = avg,
            TotalVotes = total,
            MyScore = null
        });
    }
}
