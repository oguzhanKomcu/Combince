using Combince.Shared.Core.Events.Modules.Interactions;
using Combince.Shared.Core.Messaging;
using System.Net;
using Combince.Modules.PostComments.Core.Abstractions;
using Combince.Modules.PostComments.Core.Common;
using Combince.Modules.PostComments.Core.Entities;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.PostComments.Core.Features.Comments.Commands.LikeComment;

/// <param name="LikeCount">İşlem sonrası gerçek beğeni sayısı (istemci iyimser sayacı bununla düzeltir).</param>
public record CommentLikeResponse(string Message, bool Success, bool IsLiked)
{
    public int LikeCount { get; init; }
}

public record LikeCommentCommand(Guid CommentId, Guid UserId, Guid? PostId = null) : IRequest<Result<CommentLikeResponse>>;
public record UnlikeCommentCommand(Guid CommentId, Guid UserId, Guid? PostId = null) : IRequest<Result<CommentLikeResponse>>;

public class LikeCommentCommandValidator : AbstractValidator<LikeCommentCommand>
{
    public LikeCommentCommandValidator()
    {
        RuleFor(x => x.CommentId).NotEmpty().WithMessage("Yorum kimliği zorunludur.");
        RuleFor(x => x.UserId).NotEmpty().WithMessage("Beğenmek için giriş yapmalısın.");
    }
}

public class UnlikeCommentCommandValidator : AbstractValidator<UnlikeCommentCommand>
{
    public UnlikeCommentCommandValidator()
    {
        RuleFor(x => x.CommentId).NotEmpty().WithMessage("Yorum kimliği zorunludur.");
        RuleFor(x => x.UserId).NotEmpty().WithMessage("Giriş yapmalısın.");
    }
}

public class LikeCommentCommandHandler :
    IRequestHandler<LikeCommentCommand, Result<CommentLikeResponse>>,
    IRequestHandler<UnlikeCommentCommand, Result<CommentLikeResponse>>
{
    private readonly IPostCommentsDbContext _context;
    public LikeCommentCommandHandler(IPostCommentsDbContext context) => _context = context;

    public async Task<Result<CommentLikeResponse>> Handle(LikeCommentCommand request, CancellationToken cancellationToken)
    {
        var comment = await FindCommentAsync(request.CommentId, request.PostId, cancellationToken);
        if (comment == null)
            return Result<CommentLikeResponse>.Failure("Yorum bulunamadı.", HttpStatusCode.NotFound);

        var existing = await _context.CommentLikes.IgnoreQueryFilters()
            .FirstOrDefaultAsync(l => l.CommentId == request.CommentId && l.UserId == request.UserId, cancellationToken);

        if (existing is { IsActive: true })
            return Result<CommentLikeResponse>.Success(new CommentLikeResponse("Yorum zaten beğenilmiş.", true, true) { LikeCount = await CountAsync(request.CommentId, cancellationToken) });

        if (existing != null) existing.Reactivate();
        else _context.CommentLikes.Add(new CommentLike(request.CommentId, request.UserId));

        // Beğeni + olay tek transaction. Yorumdaki LikeCount sayacı ve bildirim olayla asenkron güncellenir.
        _context.AddIntegrationEvent(new CommentLikedIntegrationEvent(comment.Id, comment.PostId, comment.UserId, request.UserId, DateTime.UtcNow));
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Çift dokunma ile gelen eşzamanlı istek: unique index ikinciyi reddeder (olay da yazılmaz), sonuç zaten "beğenildi"
            return Result<CommentLikeResponse>.Success(new CommentLikeResponse("Yorum zaten beğenilmiş.", true, true) { LikeCount = await CountAsync(request.CommentId, cancellationToken) });
        }

        return Result<CommentLikeResponse>.Success(new CommentLikeResponse("Yorum beğenildi.", true, true) { LikeCount = await CountAsync(request.CommentId, cancellationToken) });
    }

    public async Task<Result<CommentLikeResponse>> Handle(UnlikeCommentCommand request, CancellationToken cancellationToken)
    {
        var comment = await FindCommentAsync(request.CommentId, request.PostId, cancellationToken);
        if (comment == null)
            return Result<CommentLikeResponse>.Failure("Yorum bulunamadı.", HttpStatusCode.NotFound);

        var like = await _context.CommentLikes
            .FirstOrDefaultAsync(l => l.CommentId == request.CommentId && l.UserId == request.UserId, cancellationToken);

        if (like == null)
            return Result<CommentLikeResponse>.Success(new CommentLikeResponse("Beğeni zaten kaldırılmış.", true, false) { LikeCount = await CountAsync(request.CommentId, cancellationToken) });

        like.SoftDelete();
        _context.AddIntegrationEvent(new CommentUnlikedIntegrationEvent(comment.Id, comment.PostId, request.UserId, DateTime.UtcNow));
        await _context.SaveChangesAsync(cancellationToken);

        return Result<CommentLikeResponse>.Success(new CommentLikeResponse("Beğeni kaldırıldı.", true, false) { LikeCount = await CountAsync(request.CommentId, cancellationToken) });
    }

    /// <summary>Yanıttaki sayı kaynaktan okunur (unique indeksli, ucuz); kayıtlı sayaç arka planda bu değere eşitlenir.</summary>
    private Task<int> CountAsync(Guid commentId, CancellationToken ct) =>
        _context.CommentLikes.CountAsync(l => l.CommentId == commentId, ct);

    private Task<Comment?> FindCommentAsync(Guid commentId, Guid? postId, CancellationToken ct) =>
        _context.Comments.FirstOrDefaultAsync(c => c.Id == commentId && (postId == null || c.PostId == postId), ct);
}
