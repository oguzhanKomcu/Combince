using Combince.Modules.Posts.Core.Abstractions;
using Combince.Modules.Posts.Core.Common;
using Combince.Modules.Posts.Core.Entities;
using Combince.Shared.Core.Contracts;
using Combince.Shared.Core.Moderation;
using FluentValidation;
using MediatR;
using System.Net;

namespace Combince.Modules.Posts.Core.Features.Posts.Commands;

public record CreatePostResponse(
    Guid PostId,
    string MediaUrl,
    string? ThumbnailUrl,
    bool IsVideo,
    int Width,
    int Height,
    string? PlaceholderColor,
    double? DurationSeconds);

/// <param name="UserId">Her zaman JWT'den gelir, istemciden alınmaz.</param>
public record CreatePostCommand(
    Guid UserId,
    string? Description,
    MediaUpload File,
    MediaUpload? Poster,
    List<string>? Tags,
    PostAudience Audience = PostAudience.Unisex) : IRequest<Result<CreatePostResponse>>;

public class CreatePostCommandValidator : AbstractValidator<CreatePostCommand>
{
    public CreatePostCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty().WithMessage("Geçerli bir kullanıcı kimliği bulunamadı.");
        RuleFor(x => x.File).NotNull().WithMessage("Bir resim veya video seçmelisin.");
        RuleFor(x => x.Description)
            .MaximumLength(BusinessRules.Posts.DescriptionMaxLength)
            .WithMessage($"Açıklama en fazla {BusinessRules.Posts.DescriptionMaxLength} karakter olabilir.")
            .Must(ContentFilter.IsClean).WithMessage(ContentFilter.BlockedMessage).WithErrorCode(ContentFilter.ErrorCode);
        RuleFor(x => x.Tags)
            .Must(t => TagNormalizer.CountRaw(t) <= BusinessRules.Posts.MaxTags)
            .WithMessage($"En fazla {BusinessRules.Posts.MaxTags} etiket ekleyebilirsin.")
            .Must(ContentFilter.AreClean).WithMessage(ContentFilter.BlockedMessage).WithErrorCode(ContentFilter.ErrorCode);
        RuleFor(x => x.Audience).IsInEnum().WithMessage("Geçersiz kategori.");
    }
}

public class CreatePostCommandHandler : IRequestHandler<CreatePostCommand, Result<CreatePostResponse>>
{
    private readonly IPostsDbContext _context;
    private readonly IMediaService _mediaService;
    private readonly IMediaUrlBuilder _urls;
    private readonly IMediaModerator _moderator;

    public CreatePostCommandHandler(IPostsDbContext context, IMediaService mediaService, IMediaUrlBuilder urls, IMediaModerator moderator)
    {
        _context = context;
        _mediaService = mediaService;
        _urls = urls;
        _moderator = moderator;
    }

    public async Task<Result<CreatePostResponse>> Handle(CreatePostCommand request, CancellationToken cancellationToken)
    {
        PostMedia media;
        try
        {
            media = await _mediaService.ProcessAndStoreAsync(request.File, request.Poster, cancellationToken);
        }
        catch (MediaValidationException ex)
        {
            return Result<CreatePostResponse>.Failure(ex.Message, (HttpStatusCode)ex.StatusCode);
        }

        // Uygunsuz görsel hiç yayınlanmasın: denetim gönderi kaydedilmeden önce, dosyalar işlendikten sonra
        var verdict = await _moderator.CheckAsync(media, cancellationToken);
        if (!verdict.Allowed)
        {
            await _mediaService.DeleteAsync(media, CancellationToken.None);
            return Result<CreatePostResponse>.Failure(MediaModerationResult.BlockedMessage, HttpStatusCode.UnprocessableEntity);
        }

        var post = new Post(
            request.UserId,
            (request.Description ?? string.Empty).Trim(),
            media,
            TagNormalizer.Merge(request.Tags, request.Description),
            request.Audience);

        try
        {
            _context.Posts.Add(post);
            if (verdict.NeedsReview)
            {
                // Model emin değil: yayınla ama moderatör kuyruğuna düşür
                _context.PostReports.Add(new PostReport(post.Id, MediaModerationResult.SystemReporterId, ReportReason.Nudity,
                    $"Otomatik denetim: {verdict.Label}"));
            }
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Veritabanına yazılamadıysa diskte sahipsiz dosya bırakma
            await _mediaService.DeleteAsync(media, CancellationToken.None);
            throw;
        }

        return Result<CreatePostResponse>.Success(new CreatePostResponse(
            post.Id,
            _urls.ToPublicUrl(post.MediaUrl)!,
            _urls.ToPublicUrl(post.ThumbnailUrl),
            post.IsVideo,
            post.MediaWidth,
            post.MediaHeight,
            post.PlaceholderColor,
            post.DurationSeconds));
    }
}
