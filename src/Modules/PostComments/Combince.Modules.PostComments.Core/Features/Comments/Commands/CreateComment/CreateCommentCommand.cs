using System;
using System.Threading;
using System.Threading.Tasks;
using Combince.Modules.PostComments.Core.Abstractions;
using Combince.Modules.PostComments.Core.Common;
using Combince.Modules.PostComments.Core.Entities;
using MediatR;

using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.PostComments.Core.Features.Comments.Commands.CreateComment;

public record CreateCommentCommand(Guid PostId, Guid UserId, string Content, Guid? ParentCommentId = null) : IRequest<Result<CommentSuccessResponse>>;

public record CommentSuccessResponse(Guid CommentId, string Message, bool Success);

public class CreateCommentCommandHandler : IRequestHandler<CreateCommentCommand, Result<CommentSuccessResponse>>
{
    private readonly IPostCommentsDbContext _context;
    private readonly ILocalizedMessageProvider _messageProvider;

    public CreateCommentCommandHandler(
        IPostCommentsDbContext context,
        ILocalizedMessageProvider messageProvider)
    {
        _context = context;
        _messageProvider = messageProvider;
    }

    public async Task<Result<CommentSuccessResponse>> Handle(CreateCommentCommand request, CancellationToken cancellationToken)
    {
        Guid? parentCommentId = null;

        if (request.ParentCommentId.HasValue)
        {
            var parentComment = await _context.Comments
                .FirstOrDefaultAsync(c => c.Id == request.ParentCommentId.Value && c.PostId == request.PostId, cancellationToken);

            if (parentComment == null)
            {
                return Result<CommentSuccessResponse>.Failure("Yanıtlanacak yorum bulunamadı.", System.Net.HttpStatusCode.NotFound);
            }

            // Instagram stili tek seviye hiyerarşi: Yanıt bir yanıta verilmişse, ana yoruma bağlanır
            parentCommentId = parentComment.ParentCommentId ?? parentComment.Id;
        }

        var comment = new Comment(request.PostId, request.UserId, request.Content, parentCommentId);

        _context.Comments.Add(comment);
        await _context.SaveChangesAsync(cancellationToken);

        var successMessage = _messageProvider.GetMessage("UserMessages", "PostCommentsMessages:CommentSavedSuccessfully");

        return Result<CommentSuccessResponse>.Success(new CommentSuccessResponse(comment.Id, successMessage, true));
    }
}