using System.Net;
using Combince.Modules.PostComments.Core.Abstractions;
using Combince.Modules.PostComments.Core.Common;
using Combince.Modules.PostComments.Core.Features.Comments.Commands.CreateComment;
using Combince.Shared.Core.Contracts;
using Combince.Shared.Core.Moderation;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.PostComments.Core.Features.Comments.Commands.UpdateComment;

public record UpdateCommentCommand(Guid CommentId, Guid UserId, string NewContent, Guid? PostId = null) : IRequest<Result<CommentUpdateSuccessResponse>>;

public record CommentUpdateSuccessResponse(string Message, bool Success);

public class UpdateCommentCommandValidator : AbstractValidator<UpdateCommentCommand>
{
    public UpdateCommentCommandValidator()
    {
        RuleFor(x => x.CommentId).NotEmpty();
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => CommentRules.Clean(x.NewContent))
            .NotEmpty().WithMessage("Yorum boş olamaz.")
            .MaximumLength(BusinessRules.Comments.ContentMaxLength)
            .WithMessage($"Yorum en fazla {BusinessRules.Comments.ContentMaxLength} karakter olabilir.")
            .Must(ContentFilter.IsClean).WithMessage(ContentFilter.BlockedMessage).WithErrorCode(ContentFilter.ErrorCode)
            .OverridePropertyName("NewContent");
    }
}

public class UpdateCommentCommandHandler : IRequestHandler<UpdateCommentCommand, Result<CommentUpdateSuccessResponse>>
{
    private readonly IPostCommentsDbContext _context;
    private readonly ILocalizedMessageProvider _messageProvider;

    public UpdateCommentCommandHandler(IPostCommentsDbContext context, ILocalizedMessageProvider messageProvider)
    {
        _context = context;
        _messageProvider = messageProvider;
    }

    public async Task<Result<CommentUpdateSuccessResponse>> Handle(UpdateCommentCommand request, CancellationToken cancellationToken)
    {
        var comment = await _context.Comments.FirstOrDefaultAsync(c => c.Id == request.CommentId
            && (request.PostId == null || c.PostId == request.PostId), cancellationToken);

        if (comment == null)
            return Result<CommentUpdateSuccessResponse>.Failure(
                _messageProvider.GetMessage("UserMessages", "PostCommentsMessages:CommentNotFound"), HttpStatusCode.NotFound);

        if (comment.UserId != request.UserId)
            return Result<CommentUpdateSuccessResponse>.Failure("Sadece kendi yorumunu düzenleyebilirsin.", HttpStatusCode.Forbidden);

        comment.UpdateContent(CommentRules.Clean(request.NewContent));
        await _context.SaveChangesAsync(cancellationToken);

        return Result<CommentUpdateSuccessResponse>.Success(new CommentUpdateSuccessResponse(
            _messageProvider.GetMessage("UserMessages", "PostCommentsMessages:CommentUpdatedSuccessfully"), true));
    }
}
