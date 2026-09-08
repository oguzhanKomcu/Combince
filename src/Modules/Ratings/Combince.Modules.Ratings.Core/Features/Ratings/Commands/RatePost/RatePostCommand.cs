using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Combince.Modules.Ratings.Core.Abstractions;
using Combince.Modules.Ratings.Core.Common;
using Combince.Modules.Ratings.Core.Entities;
using Combince.Shared.Core.Abstractions;
using Combince.Shared.Core.Events.Modules.PostRating;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Ratings.Core.Features.Ratings.Commands.RatePost;

public record RatePostCommand(Guid PostId, Guid UserId, double Score) : IRequest<Result<RatingSuccessResponse>>;

public record RatingSuccessResponse(string Message, bool Success);

public class RatePostCommandHandler : IRequestHandler<RatePostCommand, Result<RatingSuccessResponse>>
{
    private readonly IRatingsDbContext _context;
    private readonly IEventBus _eventBus;
    private readonly ILocalizedMessageProvider _messageProvider;

    public RatePostCommandHandler(
        IRatingsDbContext context,
        IEventBus eventBus,
        ILocalizedMessageProvider messageProvider)
    {
        _context = context;
        _eventBus = eventBus;
        _messageProvider = messageProvider;
    }

    public async Task<Result<RatingSuccessResponse>> Handle(RatePostCommand request, CancellationToken cancellationToken)
    {
        var existingRating = await _context.PostRatings
            .FirstOrDefaultAsync(r => r.PostId == request.PostId && r.UserId == request.UserId, cancellationToken);

        if (existingRating != null)
        {
            // Kullanici daha once oy vermisse puanini guncelle
            existingRating.UpdateScore(request.Score);
        }
        else
        {
            // Ilk kez oy veriyorsa yeni kayit ekle
            var newRating = new PostRating(request.PostId, request.UserId, request.Score);
            _context.PostRatings.Add(newRating);
        }

        await _context.SaveChangesAsync(cancellationToken);

        var allRatingsForPost = await _context.PostRatings
            .Where(r => r.PostId == request.PostId)
            .Select(r => r.Score)
            .ToListAsync(cancellationToken);

        int totalPostVotes = allRatingsForPost.Count;
        double rawPostAverage = totalPostVotes > 0 ? allRatingsForPost.Average() : 0;
        double averagePostRating = Math.Round(rawPostAverage, 1);

        await _eventBus.PublishAsync(new PostRatingUpdatedIntegrationEvent(
            request.PostId,
            averagePostRating,
            totalPostVotes
        ), cancellationToken);

        var successMessage = _messageProvider.GetMessage("UserMessages", "Ratings:RatingSavedSuccessfully");
        return Result<RatingSuccessResponse>.Success(new RatingSuccessResponse(successMessage, true));
    }
}
