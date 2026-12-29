using Combince.Shared.Core.Events.Modules.Interactions;
using Combince.Shared.Core.Messaging;
using System.Net;
using Combince.Modules.PostComments.Core.Abstractions;
using Combince.Modules.PostComments.Core.Common;
using Combince.Modules.PostComments.Core.Entities;
using Combince.Shared.Core.Contracts;
using Combince.Shared.Core.Moderation;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.PostComments.Core.Features.Comments.Commands.CreateComment;

// ─────────────────────────────────────────────────────────────────────────────
// YORUM KURALLARI
//  1. Yorum yapmak için giriş yapmış olmak gerekir; kullanıcı kimliği her zaman JWT'den alınır.
//  2. İçerik boşluklardan arındırılır; boş olamaz, en fazla 500 karakter olabilir.
//  3. Yorum yapılan kombin var ve aktif olmalı.
//  4. Yanıtlar tek seviyelidir (Instagram gibi): yanıta yanıt verilirse ana yoruma bağlanır.
//  5. Yanıtlanan yorum aynı kombine ait ve aktif olmalı.
//  6. Yorumu sadece sahibi düzenleyebilir; düzenlenen yorum "düzenlendi" olarak işaretlenir.
//  7. Yorumu sahibi VEYA kombinin sahibi silebilir; ana yorum silinince yanıtları ve beğenileri de silinir.
//  8. Bir kullanıcı bir yorumu bir kez beğenebilir; beğeni/geri alma idempotenttir (tekrar çağrı hata vermez).
//  9. Spam koruması: kullanıcı başına dakikada en fazla 10 yorum (rate limit, Host katmanında).
// ─────────────────────────────────────────────────────────────────────────────

public record CreateCommentCommand(Guid PostId, Guid UserId, string Content, Guid? ParentCommentId = null) : IRequest<Result<CommentSuccessResponse>>;

public record CommentSuccessResponse(Guid CommentId, string Message, bool Success)
{
    public Guid? ParentCommentId { get; init; }
    public string Content { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
}

public static class CommentRules
{
    public static string Clean(string? content) => (content ?? string.Empty).Trim();

    /// <summary>Bildirimde gösterilecek kısa metin (en fazla 80 karakter).</summary>
    public static string Preview(string content) => content.Length <= 80 ? content : content[..77].TrimEnd() + "...";
}

public class CreateCommentCommandValidator : AbstractValidator<CreateCommentCommand>
{
    public CreateCommentCommandValidator()
    {
        RuleFor(x => x.PostId).NotEmpty().WithMessage("Kombin kimliği zorunludur.");
        RuleFor(x => x.UserId).NotEmpty().WithMessage("Yorum yapmak için giriş yapmalısın.");
        RuleFor(x => CommentRules.Clean(x.Content))
            .NotEmpty().WithMessage("Yorum boş olamaz.")
            .MaximumLength(BusinessRules.Comments.ContentMaxLength)
            .WithMessage($"Yorum en fazla {BusinessRules.Comments.ContentMaxLength} karakter olabilir.")
            .Must(ContentFilter.IsClean).WithMessage(ContentFilter.BlockedMessage).WithErrorCode(ContentFilter.ErrorCode)
            .OverridePropertyName("Content");
    }
}

public class CreateCommentCommandHandler : IRequestHandler<CreateCommentCommand, Result<CommentSuccessResponse>>
{
    private readonly IPostCommentsDbContext _context;
    private readonly ILocalizedMessageProvider _messageProvider;
    private readonly IPostLookup _posts;

    public CreateCommentCommandHandler(IPostCommentsDbContext context, ILocalizedMessageProvider messageProvider, IPostLookup posts)
    {
        _context = context;
        _messageProvider = messageProvider;
        _posts = posts;
    }

    public async Task<Result<CommentSuccessResponse>> Handle(CreateCommentCommand request, CancellationToken cancellationToken)
    {
        var postOwnerId = await _posts.GetActivePostOwnerAsync(request.PostId, cancellationToken);
        if (postOwnerId == null)
            return Result<CommentSuccessResponse>.Failure("Yorum yapılmak istenen kombin bulunamadı.", HttpStatusCode.NotFound);

        Guid? parentCommentId = null;
        Guid? parentAuthorId = null;
        if (request.ParentCommentId.HasValue)
        {
            var parent = await _context.Comments.AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == request.ParentCommentId.Value && c.PostId == request.PostId, cancellationToken);

            if (parent == null)
                return Result<CommentSuccessResponse>.Failure("Yanıtlanacak yorum bulunamadı.", HttpStatusCode.NotFound);

            parentCommentId = parent.ParentCommentId ?? parent.Id;
            // Bildirim, kullanıcının yanıtladığı yorumun yazarına gider (tek seviyeye düzleştirilse de)
            parentAuthorId = parent.UserId;
        }

        var comment = new Comment(request.PostId, request.UserId, CommentRules.Clean(request.Content), parentCommentId);
        _context.Comments.Add(comment);
        // Yorum + olay tek transaction: postun yorum sayacı (Posts) ve bildirim (Social) bu olayla güncellenir
        _context.AddIntegrationEvent(new CommentCreatedIntegrationEvent(
            comment.Id, comment.PostId, postOwnerId.Value, comment.UserId, comment.ParentCommentId, parentAuthorId,
            CommentRules.Preview(comment.Content), comment.CreatedAt));
        await _context.SaveChangesAsync(cancellationToken);

        var successMessage = _messageProvider.GetMessage("UserMessages", "PostCommentsMessages:CommentSavedSuccessfully");
        return Result<CommentSuccessResponse>.Success(new CommentSuccessResponse(comment.Id, successMessage, true)
        {
            ParentCommentId = comment.ParentCommentId,
            Content = comment.Content,
            CreatedAt = comment.CreatedAt
        });
    }
}
