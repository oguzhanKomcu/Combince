using System.Net;
using Combince.Modules.Ratings.Core.Abstractions;
using Combince.Modules.Ratings.Core.Common;
using Combince.Modules.Ratings.Core.Entities;
using Combince.Shared.Core.Abstractions;
using Combince.Shared.Core.Contracts;
using Combince.Shared.Core.Events.Modules.Interactions;
using Combince.Shared.Core.Messaging;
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
//
// AKIŞ (event-driven):
//  İstek: oy satırı + PostRated olayı aynı transaction'da yazılır (outbox) -> kullanıcıya hemen döner.
//  Arka plan: Ratings ortalamayı hesaplar -> PostRatingUpdated -> Posts kartı günceller -> UserRatingUpdated
//             -> Users profil skorunu günceller. Social aynı PostRated olayından bildirimi üretir.
//  Yanıttaki ortalama, istemcinin anında göstermesi için aynı istekte okunur (yazma değil, okuma).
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
    private readonly ILocalizedMessageProvider _messageProvider;
    private readonly IPostLookup _posts;

    public RatePostCommandHandler(IRatingsDbContext context, ILocalizedMessageProvider messageProvider, IPostLookup posts)
    {
        _context = context;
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

        double? previousScore = existing is { IsActive: true } ? existing.Score : null;
        if (existing == null)
            _context.PostRatings.Add(new PostRating(request.PostId, request.UserId, request.Score));
        else if (existing.IsActive)
            existing.UpdateScore(request.Score);
        else
            existing.Reactivate(request.Score);

        // Aynı puan tekrar gönderildiyse (çift dokunma) olay üretme: ortalama ve bildirim değişmez
        bool changed = previousScore == null || Math.Abs(previousScore.Value - request.Score) > 1e-9;
        OutboxMessage? evt = null;
        if (changed)
        {
            evt = OutboxMessage.From(new PostRatedIntegrationEvent(request.PostId, ownerId.Value, request.UserId,
                request.Score, previousScore, DateTime.UtcNow));
            _context.OutboxMessages.Add(evt);
        }

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Aynı anda iki istek: unique index (PostId, UserId) ikinciyi reddeder -> kazananın üstüne güncelleme olarak yaz
            foreach (var entry in _context.PostRatings.Local.Where(r => r.PostId == request.PostId && r.UserId == request.UserId).ToList())
                _context.PostRatings.Entry(entry).State = EntityState.Detached;
            if (evt != null) _context.OutboxMessages.Entry(evt).State = EntityState.Detached;

            var winner = await _context.PostRatings.IgnoreQueryFilters()
                .FirstAsync(r => r.PostId == request.PostId && r.UserId == request.UserId, cancellationToken);
            double? winnerScore = winner.IsActive ? winner.Score : null;
            winner.Reactivate(request.Score);
            _context.AddIntegrationEvent(new PostRatedIntegrationEvent(request.PostId, ownerId.Value, request.UserId,
                request.Score, winnerScore, DateTime.UtcNow));
            await _context.SaveChangesAsync(cancellationToken);
        }

        var (avg, total) = await RatingAggregates.ComputeAsync(_context, request.PostId, cancellationToken);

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
    /// <summary>Ortalamayı veritabanında hesaplar (tüm puanları belleğe çekmez).</summary>
    public static async Task<(double avg, int total)> ComputeAsync(IRatingsDbContext context, Guid postId, CancellationToken ct)
    {
        var agg = await context.PostRatings
            .Where(r => r.PostId == postId)
            .GroupBy(r => r.PostId)
            .Select(g => new { Count = g.Count(), Avg = g.Average(r => r.Score) })
            .FirstOrDefaultAsync(ct);

        int total = agg?.Count ?? 0;
        double avg = total > 0 ? Math.Round(agg!.Avg, 1, MidpointRounding.AwayFromZero) : 0;

        return (avg, total);
    }
}
