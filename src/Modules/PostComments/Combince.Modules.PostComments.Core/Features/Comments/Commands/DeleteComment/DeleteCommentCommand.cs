using Combince.Shared.Core.Events.Modules.Interactions;
using Combince.Shared.Core.Messaging;
using System.Net;
using Combince.Modules.PostComments.Core.Abstractions;
using Combince.Modules.PostComments.Core.Common;
using Combince.Shared.Core.Contracts;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.PostComments.Core.Features.Comments.Commands.DeleteComment;

public record CommentDeleteSuccessResponse(string Message, bool Success);
public record DeleteCommentCommand(Guid CommentId, Guid UserId, Guid? PostId = null) : IRequest<Result<CommentDeleteSuccessResponse>>;

public class DeleteCommentCommandValidator : AbstractValidator<DeleteCommentCommand>
{
    public DeleteCommentCommandValidator(ILocalizedMessageProvider messageProvider)
    {
        RuleFor(x => x.CommentId).NotEmpty()
            .WithMessage(_ => messageProvider.GetMessage("ValidationMessages", "PostComments:CommentIdNotEmpty"));
        RuleFor(x => x.UserId).NotEmpty()
            .WithMessage(_ => messageProvider.GetMessage("ValidationMessages", "PostComments:UserIdNotEmpty"));
    }
}

public class DeleteCommentCommandHandler : IRequestHandler<DeleteCommentCommand, Result<CommentDeleteSuccessResponse>>
{
    private readonly IPostCommentsDbContext _context;
    private readonly ILocalizedMessageProvider _messageProvider;
    private readonly IPostLookup _posts;

    public DeleteCommentCommandHandler(IPostCommentsDbContext context, ILocalizedMessageProvider messageProvider, IPostLookup posts)
    {
        _context = context;
        _messageProvider = messageProvider;
        _posts = posts;
    }

    public async Task<Result<CommentDeleteSuccessResponse>> Handle(DeleteCommentCommand request, CancellationToken cancellationToken)
    {
        var comment = await _context.Comments.FirstOrDefaultAsync(c => c.Id == request.CommentId
            && (request.PostId == null || c.PostId == request.PostId), cancellationToken);

        if (comment == null)
            return Result<CommentDeleteSuccessResponse>.Failure(
                _messageProvider.GetMessage("UserMessages", "PostCommentsMessages:CommentNotFound"), HttpStatusCode.NotFound);

        // Yorumu sahibi veya kombinin sahibi silebilir
        if (comment.UserId != request.UserId)
        {
            var postOwner = await _posts.GetActivePostOwnerAsync(comment.PostId, cancellationToken);
            if (postOwner != request.UserId)
                return Result<CommentDeleteSuccessResponse>.Failure("Bu yorumu silme yetkin yok.", HttpStatusCode.Forbidden);
        }

        comment.SoftDelete();

        var replies = await _context.Comments.Where(c => c.ParentCommentId == comment.Id).ToListAsync(cancellationToken);
        foreach (var reply in replies) reply.SoftDelete();

        var targetIds = replies.Select(r => r.Id).Append(comment.Id).ToList();
        var likes = await _context.CommentLikes.Where(l => targetIds.Contains(l.CommentId)).ToListAsync(cancellationToken);
        foreach (var like in likes) like.SoftDelete();

        // Sayaç (Posts) silinen yorum + yanıt kadar düşer, bu yorumlara ait bildirimler (Social) kalkar
        _context.AddIntegrationEvent(new CommentDeletedIntegrationEvent(comment.Id, comment.PostId, targetIds, DateTime.UtcNow));
        await _context.SaveChangesAsync(cancellationToken);

        return Result<CommentDeleteSuccessResponse>.Success(new CommentDeleteSuccessResponse(
            _messageProvider.GetMessage("UserMessages", "PostCommentsMessages:CommentDeletedSuccessfully"), true));
    }
}
