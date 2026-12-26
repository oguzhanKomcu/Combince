using Combince.Modules.Social.Core.Common;
using MediatR;
using FluentValidation;
using System.Net;
using Microsoft.EntityFrameworkCore;
using Combince.Modules.Social.Core.Abstractions;
using Combince.Modules.Social.Core.Entities;
using Combince.Shared.Core.Contracts;

namespace Combince.Modules.Social.Core.Features.SavedPosts.Commands.SavePost;

public record SavePostCommand(Guid UserId, Guid PostId) : IRequest<Result<Guid>>;

public class SavePostCommandValidator : AbstractValidator<SavePostCommand>
{
    public SavePostCommandValidator(ILocalizedMessageProvider messageProvider)
    {
        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage(messageProvider.GetMessage("ValidationMessages", "Social:FollowerIdRequired")); 

        RuleFor(x => x.PostId)
            .NotEmpty().WithMessage(messageProvider.GetMessage("ValidationMessages", "Ratings:PostIdNotEmpty"));
    }
}

public class SavePostCommandHandler : IRequestHandler<SavePostCommand, Result<Guid>>
{
    private readonly ISocialDbContext _context;
    private readonly ILocalizedMessageProvider _messageProvider;
    private readonly IPostLookup _posts;

    public SavePostCommandHandler(ISocialDbContext context, ILocalizedMessageProvider messageProvider, IPostLookup posts)
    {
        _posts = posts;
        _context = context;
        _messageProvider = messageProvider;
    }

    public async Task<Result<Guid>> Handle(SavePostCommand request, CancellationToken cancellationToken)
    {
        var alreadySaved = await _context.SavedPosts
            .AnyAsync(x => x.UserId == request.UserId && x.PostId == request.PostId, cancellationToken);

        // Kural: kaydetme idempotenttir; zaten kayıtlıysa hata değil başarı döner
        if (alreadySaved)
        {
            var existingId = await _context.SavedPosts.Where(x => x.UserId == request.UserId && x.PostId == request.PostId).Select(x => x.Id).FirstAsync(cancellationToken);
            return Result<Guid>.Success(existingId);
        }

        // Kural: sadece var olan ve aktif kombinler kaydedilebilir
        if (await _posts.GetActivePostOwnerAsync(request.PostId, cancellationToken) == null)
            return Result<Guid>.Failure("Kaydedilmek istenen kombin bulunamadı.", HttpStatusCode.NotFound);

        var savedPost = new SavedPost(request.UserId, request.PostId);

        _context.SavedPosts.Add(savedPost);
        await _context.SaveChangesAsync(cancellationToken);

        return Result<Guid>.Success(savedPost.Id);
    }
}