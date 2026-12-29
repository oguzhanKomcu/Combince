using Combince.Modules.Posts.Core.Abstractions;
using Combince.Modules.Posts.Core.Common;
using Combince.Modules.Posts.Core.Entities;
using Combince.Shared.Core.Contracts;
using Combince.Shared.Core.Moderation;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using System.Net;

namespace Combince.Modules.Posts.Core.Features.Posts.Commands.UpdatePost;

/// <summary>Sadece gönderilen alanlar güncellenir (null = değiştirme). Medya değiştirilemez; yeni medya için yeni post açılır.</summary>
public record UpdatePostRequest(string? Description, List<string>? Tags = null, PostAudience? Audience = null);

public record UpdatePostCommand(Guid PostId, Guid UserId, string? Description, List<string>? Tags = null, PostAudience? Audience = null) : IRequest<Result<Unit>>;

public class UpdatePostCommandValidator : AbstractValidator<UpdatePostCommand>
{
    public UpdatePostCommandValidator()
    {
        RuleFor(x => x.PostId).NotEmpty();
        RuleFor(x => x.Description)
            .MaximumLength(BusinessRules.Posts.DescriptionMaxLength)
            .WithMessage($"Açıklama en fazla {BusinessRules.Posts.DescriptionMaxLength} karakter olabilir.")
            .Must(ContentFilter.IsClean).WithMessage(ContentFilter.BlockedMessage).WithErrorCode(ContentFilter.ErrorCode);
        RuleFor(x => x.Tags)
            .Must(t => t == null || TagNormalizer.CountRaw(t) <= BusinessRules.Posts.MaxTags)
            .WithMessage($"En fazla {BusinessRules.Posts.MaxTags} etiket ekleyebilirsin.")
            .Must(ContentFilter.AreClean).WithMessage(ContentFilter.BlockedMessage).WithErrorCode(ContentFilter.ErrorCode);
        RuleFor(x => x.Audience).Must(a => a == null || Enum.IsDefined(a.Value)).WithMessage("Geçersiz kategori.");
        RuleFor(x => x).Must(x => x.Description != null || x.Tags != null || x.Audience != null)
            .WithMessage("Güncellenecek bir alan göndermelisin.");
    }
}

public class UpdatePostCommandHandler : IRequestHandler<UpdatePostCommand, Result<Unit>>
{
    private readonly IPostsDbContext _context;
    private readonly ILocalizedMessageProvider _messageProvider;

    public UpdatePostCommandHandler(IPostsDbContext context, ILocalizedMessageProvider messageProvider)
    {
        _context = context;
        _messageProvider = messageProvider;
    }

    public async Task<Result<Unit>> Handle(UpdatePostCommand request, CancellationToken cancellationToken)
    {
        var post = await _context.Posts.FirstOrDefaultAsync(p => p.Id == request.PostId, cancellationToken);
        if (post == null)
            return Result<Unit>.Failure(_messageProvider.GetUserMessage("Posts:PostNotFound"), HttpStatusCode.NotFound);

        if (post.UserId != request.UserId)
            return Result<Unit>.Failure(_messageProvider.GetUserMessage("Posts:UnauthorizedPostAction"), HttpStatusCode.Forbidden);

        post.UpdateDetails(
            request.Description?.Trim(),
            request.Tags == null && request.Description == null ? null : TagNormalizer.Merge(request.Tags ?? (request.Description != null ? null : post.Tags), request.Description ?? post.Description),
            request.Audience);
        await _context.SaveChangesAsync(cancellationToken);
        return Result<Unit>.Success(Unit.Value);
    }
}
