using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Combince.Modules.Posts.Core.Abstractions;
using Combince.Modules.Posts.Core.Common;
using Combince.Shared.Core.Abstractions;
using Combince.Shared.Core.Events.Modules.Post;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Posts.Core.Features.Posts.Commands.DeletePost;

public record DeletePostResponse(string Message, bool Success);

public record DeletePostCommand(Guid PostId, Guid UserId) : IRequest<Result<DeletePostResponse>>;

public class DeletePostCommandValidator : AbstractValidator<DeletePostCommand>
{
    public DeletePostCommandValidator()
    {
        RuleFor(x => x.PostId).NotEmpty().WithMessage("PostId zorunludur.");
        RuleFor(x => x.UserId).NotEmpty().WithMessage("UserId zorunludur.");
    }
}

public class DeletePostCommandHandler : IRequestHandler<DeletePostCommand, Result<DeletePostResponse>>
{
    private readonly IPostsDbContext _context;
    private readonly IEventBus _eventBus;
    private readonly ILocalizedMessageProvider _messageProvider;

    public DeletePostCommandHandler(
        IPostsDbContext context,
        IEventBus _eventBus,
        ILocalizedMessageProvider messageProvider)
    {
        _context = context;
        this._eventBus = _eventBus;
        _messageProvider = messageProvider;
    }

    public async Task<Result<DeletePostResponse>> Handle(DeletePostCommand request, CancellationToken cancellationToken)
    {
        var post = await _context.Posts
            .FirstOrDefaultAsync(p => p.Id == request.PostId, cancellationToken);

        if (post == null)
        {
            var notFoundMsg = _messageProvider.GetUserMessage("Posts:PostNotFound") ?? "Post bulunamadı.";
            return Result<DeletePostResponse>.Failure(notFoundMsg, HttpStatusCode.NotFound);
        }

        if (post.UserId != request.UserId)
        {
            var unauthorizedMsg = _messageProvider.GetUserMessage("Posts:UnauthorizedPostAction") ?? "Bu işlem için yetkiniz yok.";
            return Result<DeletePostResponse>.Failure(unauthorizedMsg, HttpStatusCode.Forbidden);
        }

        post.SoftDelete();
        await _context.SaveChangesAsync(cancellationToken);

        await _eventBus.PublishAsync(new PostDeletedIntegrationEvent(post.Id, post.DeletedAt ?? DateTime.UtcNow), cancellationToken);

        return Result<DeletePostResponse>.Success(new DeletePostResponse("Post başarıyla silindi.", true));
    }
}
