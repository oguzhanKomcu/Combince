using System;
using System.Threading;
using System.Threading.Tasks;
using Combince.Modules.PostComments.Core.Abstractions;
using Combince.Modules.PostComments.Core.Common;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.PostComments.Core.Features.Comments.Commands.DeleteComment;

public record CommentDeleteSuccessResponse(string Message, bool Success);
public record DeleteCommentCommand(Guid CommentId, Guid UserId) : IRequest<Result<CommentDeleteSuccessResponse>>;
public class DeleteCommentCommandValidator : AbstractValidator<DeleteCommentCommand>
{
    public DeleteCommentCommandValidator(ILocalizedMessageProvider messageProvider)
    {
        RuleFor(x => x.CommentId)
            .NotEmpty()
            .WithMessage(_ => messageProvider.GetMessage("ValidationMessages", "PostComments:CommentIdNotEmpty"));

        RuleFor(x => x.UserId)
            .NotEmpty()
            .WithMessage(_ => messageProvider.GetMessage("ValidationMessages", "PostComments:UserIdNotEmpty"));
    }
}

public class DeleteCommentCommandHandler : IRequestHandler<DeleteCommentCommand, Result<CommentDeleteSuccessResponse>>
{
    private readonly IPostCommentsDbContext _context;
    private readonly ILocalizedMessageProvider _messageProvider;

    public DeleteCommentCommandHandler(
        IPostCommentsDbContext context,
        ILocalizedMessageProvider messageProvider)
    {
        _context = context;
        _messageProvider = messageProvider;
    }

    public async Task<Result<CommentDeleteSuccessResponse>> Handle(DeleteCommentCommand request, CancellationToken cancellationToken)
    {
        var comment = await _context.Comments
            .FirstOrDefaultAsync(c => c.Id == request.CommentId && c.UserId == request.UserId, cancellationToken);

        if (comment == null)
        {
            var notFoundMessage = _messageProvider.GetMessage("UserMessages", "PostCommentsMessages:CommentNotFound");
            return Result<CommentDeleteSuccessResponse>.Failure(notFoundMessage, System.Net.HttpStatusCode.NotFound);
        }

        comment.SoftDelete();

        // 1. Varsa alt yanıtları pasife çek
        var replies = await _context.Comments
            .Where(c => c.ParentCommentId == comment.Id)
            .ToListAsync(cancellationToken);

        foreach (var reply in replies)
        {
            reply.SoftDelete();
        }

        // 2. Yorum ve yanıtlarının beğenilerini pasife çek
        var targetCommentIds = replies.Select(r => r.Id).Append(comment.Id).ToList();
        var likes = await _context.CommentLikes
            .Where(l => targetCommentIds.Contains(l.CommentId))
            .ToListAsync(cancellationToken);

        foreach (var like in likes)
        {
            like.SoftDelete();
        }

        await _context.SaveChangesAsync(cancellationToken);

        var successMessage = _messageProvider.GetMessage("UserMessages", "PostCommentsMessages:CommentDeletedSuccessfully");

        return Result<CommentDeleteSuccessResponse>.Success(new CommentDeleteSuccessResponse(successMessage, true));
    }
}