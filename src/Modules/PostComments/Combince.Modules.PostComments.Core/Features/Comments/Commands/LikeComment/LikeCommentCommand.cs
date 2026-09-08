using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Combince.Modules.PostComments.Core.Abstractions;
using Combince.Modules.PostComments.Core.Common;
using Combince.Modules.PostComments.Core.Entities;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.PostComments.Core.Features.Comments.Commands.LikeComment;

public record CommentLikeResponse(string Message, bool Success, bool IsLiked);

public record LikeCommentCommand(Guid CommentId, Guid UserId) : IRequest<Result<CommentLikeResponse>>;

public class LikeCommentCommandValidator : AbstractValidator<LikeCommentCommand>
{
    public LikeCommentCommandValidator()
    {
        RuleFor(x => x.CommentId).NotEmpty().WithMessage("CommentId zorunludur.");
        RuleFor(x => x.UserId).NotEmpty().WithMessage("UserId zorunludur.");
    }
}

public class LikeCommentCommandHandler : IRequestHandler<LikeCommentCommand, Result<CommentLikeResponse>>
{
    private readonly IPostCommentsDbContext _context;

    public LikeCommentCommandHandler(IPostCommentsDbContext context)
    {
        _context = context;
    }

    public async Task<Result<CommentLikeResponse>> Handle(LikeCommentCommand request, CancellationToken cancellationToken)
    {
        var comment = await _context.Comments
            .FirstOrDefaultAsync(c => c.Id == request.CommentId, cancellationToken);

        if (comment == null)
        {
            return Result<CommentLikeResponse>.Failure("Yorum bulunamadı.", HttpStatusCode.NotFound);
        }

        var existingLike = await _context.CommentLikes
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(l => l.CommentId == request.CommentId && l.UserId == request.UserId, cancellationToken);

        if (existingLike != null)
        {
            if (existingLike.IsActive)
            {
                return Result<CommentLikeResponse>.Success(new CommentLikeResponse("Yorum zaten beğenilmiş.", true, true));
            }

            existingLike.Reactivate();
        }
        else
        {
            var newLike = new CommentLike(request.CommentId, request.UserId);
            _context.CommentLikes.Add(newLike);
        }

        comment.IncrementLikeCount();
        await _context.SaveChangesAsync(cancellationToken);

        return Result<CommentLikeResponse>.Success(new CommentLikeResponse("Yorum beğenildi.", true, true));
    }
}

public record UnlikeCommentCommand(Guid CommentId, Guid UserId) : IRequest<Result<CommentLikeResponse>>;

public class UnlikeCommentCommandValidator : AbstractValidator<UnlikeCommentCommand>
{
    public UnlikeCommentCommandValidator()
    {
        RuleFor(x => x.CommentId).NotEmpty().WithMessage("CommentId zorunludur.");
        RuleFor(x => x.UserId).NotEmpty().WithMessage("UserId zorunludur.");
    }
}

public class UnlikeCommentCommandHandler : IRequestHandler<UnlikeCommentCommand, Result<CommentLikeResponse>>
{
    private readonly IPostCommentsDbContext _context;

    public UnlikeCommentCommandHandler(IPostCommentsDbContext context)
    {
        _context = context;
    }

    public async Task<Result<CommentLikeResponse>> Handle(UnlikeCommentCommand request, CancellationToken cancellationToken)
    {
        var like = await _context.CommentLikes
            .FirstOrDefaultAsync(l => l.CommentId == request.CommentId && l.UserId == request.UserId, cancellationToken);

        if (like == null)
        {
            return Result<CommentLikeResponse>.Success(new CommentLikeResponse("Beğeni zaten kaldırılmış veya bulunamadı.", true, false));
        }

        like.SoftDelete();

        var comment = await _context.Comments
            .FirstOrDefaultAsync(c => c.Id == request.CommentId, cancellationToken);

        if (comment != null)
        {
            comment.DecrementLikeCount();
        }

        await _context.SaveChangesAsync(cancellationToken);

        return Result<CommentLikeResponse>.Success(new CommentLikeResponse("Beğeni kaldırıldı.", true, false));
    }
}
