using System.Net;
using Combince.Modules.Ratings.Core.Abstractions;
using Combince.Modules.Ratings.Core.Common;
using Combince.Modules.Ratings.Core.Entities;
using Combince.Shared.Core.Abstractions;
using Combince.Shared.Core.Contracts;
using Combince.Shared.Core.Events.Modules.PostRating;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Ratings.Core.Features.Ratings.Commands.RatePost;

// ─────────────────────────────────────────────────────────────────────────────
// PUANLAMA KURALLARI
//  1. Puan 1.0 – 10.0 arasında olmalı ve 0.5'in katı olmalı (1, 1.5, 2 … 10).
//  2. Puan verilen kombin var ve aktif olmalı.
//  3. Kullanıcı kendi kombinine puan veremez.
//  4. Kullanıcı bir kombine tek oy verir; tekrar puan verirse oyu güncellenir.
//  5. Kullanıcı oyunu geri çekebilir; geri çekilen oy ortalamaya katılmaz.
//  6. Ortalama 1 ondalığa yuvarlanır ve posta/kullanıcı skoruna olayla yansıtılır.
// ─────────────────────────────────────────────────────────────────────────────

public record RatePostCommand(Guid PostId, Guid UserId, double Score) : IRequest<Result<RatingSuccessResponse>>;

/// <param name="AverageRating">Güncel ortalama (istemci iyimser güncellemeyi bununla düzeltir).</param>
public record RatingSuccessResponse(string Message, bool Success)
{
    public double AverageRating { get; init; }
    public int TotalVotes { get; init; }
    public double? MyScore { get; init; }
}

public static class RatingRules
{
    public static bool IsValidScore(double score) =>
        score >= BusinessRules.Ratings.MinScore &&
        score <= BusinessRules.Ratings.MaxScore &&
        Math.Abs(score / BusinessRules.Ratings.Step - Math.Round(score / BusinessRules.Ratings.Step)) < 1e-9;
}

public class RatePostCommandValidator : AbstractValidator<RatePostCommand>
{
    public RatePostCommandValidator()
    {
        RuleFor(x => x.PostId).NotEmpty().WithMessage("Kombin kimliği zorunludur.");
        RuleFor(x => x.UserId).NotEmpty().WithMessage("Geçerli bir kullanıcı kimliği bulunamadı.");
        RuleFor(x => x.Score)
            .Must(RatingRules.IsValidScore)
            .WithMessage("Puan 1 ile 10 arasında ve 0.5'lik adımlarla olmalı.");
    }
}

public class RatePostCommandHandler : IRequestHandler<RatePostCommand, Result<RatingSuccessResponse>>
{
    private readonly IRatingsDbContext _context;
    private readonly IEventBus _eventBus;
    private readonly ILocalizedMessageProvider _messageProvider;
    private readonly IPostLookup _posts;

    public RatePostCommandHandler(IRatingsDbContext context, IEventBus eventBus, ILocalizedMessageProvider messageProvider, IPostLookup posts)
    {
        _context = context;
        _eventBus = eventBus;
        _messageProvider = messageProvider;
        _posts = posts;
    }

    public async Task<Result<RatingSuccessResponse>> Handle(RatePostCommand request, CancellationToken cancellationToken)
    {
        var ownerId = await _posts.GetActivePostOwnerAsync(request.PostId, cancellationToken);
        if (ownerId == null)
            return Result<RatingSuccessResponse>.Failure(
                _messageProvider.GetMessage("UserMessages", "RatingsMessages:PostNotFoundForRating"), HttpStatusCode.NotFound);

        if (ownerId == request.UserId)
            return Result<RatingSuccessResponse>.Failure("Kendi kombinine puan veremezsin.", HttpStatusCode.Forbidden);

        var existing = await _context.PostRatings
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.PostId == request.PostId && r.UserId == request.UserId, cancellationToken);

        if (existing == null)
            _context.PostRatings.Add(new PostRating(request.PostId, request.UserId, request.Score));
        else if (existing.IsActive)
            existing.UpdateScore(request.Score);
        else
            existing.Reactivate(request.Score);

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Aynı anda iki istek: unique index (PostId, UserId) ikinciyi reddeder -> güncelleme olarak tekrar dene
            var winner = await _context.PostRatings.IgnoreQueryFilters()
                .FirstAsync(r => r.PostId == request.PostId && r.UserId == request.UserId, cancellationToken);
            winner.Reactivate(request.Score);
            await _context.SaveChangesAsync(cancellationToken);
        }

        var (avg, total) = await RatingAggregates.PublishAsync(_context, _eventBus, request.PostId, cancellationToken);

        var successMessage = _messageProvider.GetMessage("UserMessages", "RatingsMessages:RatingSavedSuccessfully");
        return Result<RatingSuccessResponse>.Success(new RatingSuccessResponse(successMessage, true)
        {
            AverageRating = avg,
            TotalVotes = total,
            MyScore = request.Score
        });
    }
}

public static class RatingAggregates
{
    /// <summary>Ortalamayı veritabanında hesaplar (tüm puanları belleğe çekmez) ve olayı yayınlar.</summary>
    public static async Task<(double avg, int total)> PublishAsync(IRatingsDbContext context, IEventBus bus, Guid postId, CancellationToken ct)
    {
        var agg = await context.PostRatings
            .Where(r => r.PostId == postId)
            .GroupBy(r => r.PostId)
            .Select(g => new { Count = g.Count(), Avg = g.Average(r => r.Score) })
            .FirstOrDefaultAsync(ct);

        int total = agg?.Count ?? 0;
        double avg = total > 0 ? Math.Round(agg!.Avg, 1, MidpointRounding.AwayFromZero) : 0;

        await bus.PublishAsync(new PostRatingUpdatedIntegrationEvent(postId, avg, total), ct);
        return (avg, total);
    }
}
