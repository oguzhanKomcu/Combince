using System.Net;
using Combince.Modules.Posts.Core.Abstractions;
using Combince.Modules.Posts.Core.Common;
using Combince.Modules.Posts.Core.Entities;
using Combince.Shared.Core.Contracts;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Posts.Core.Features.Moderation;

// ─────────────────────────────────────────────────────────────────────────────
// ŞİKAYET KURALLARI
//  1. Şikayet için giriş gerekir; şikayet eden her zaman JWT'den alınır.
//  2. Kişi kendi gönderisini şikayet edemez.
//  3. Aynı kişi aynı gönderiyi bir kez şikayet eder; tekrar istek hata vermez (idempotent).
//  4. Bekleyen şikayeti olan farklı kişi sayısı BusinessRules.Moderation.AutoHideReports'a ulaşınca
//     gönderi moderatör bakana kadar herkesten gizlenir.
//  5. Moderatör "uygun" derse gönderi geri açılır ve o şikayetler kapanır; yeni şikayetler sıfırdan sayılır.
// ─────────────────────────────────────────────────────────────────────────────

public record ReportPostRequest(ReportReason Reason, string? Note = null);

public record ReportPostCommand(Guid PostId, Guid ReporterId, ReportReason Reason, string? Note) : IRequest<Result<ReportPostResponse>>;

public record ReportPostResponse(bool Success, string Message);

public class ReportPostCommandValidator : AbstractValidator<ReportPostCommand>
{
    public ReportPostCommandValidator()
    {
        RuleFor(x => x.PostId).NotEmpty().WithMessage("Gönderi kimliği zorunludur.");
        RuleFor(x => x.ReporterId).NotEmpty().WithMessage("Şikayet etmek için giriş yapmalısın.");
        RuleFor(x => x.Reason).IsInEnum().WithMessage("Geçersiz şikayet sebebi.");
        RuleFor(x => x.Note)
            .MaximumLength(BusinessRules.Moderation.ReportNoteMaxLength)
            .WithMessage($"Açıklama en fazla {BusinessRules.Moderation.ReportNoteMaxLength} karakter olabilir.");
    }
}

public class ReportPostCommandHandler : IRequestHandler<ReportPostCommand, Result<ReportPostResponse>>
{
    private const string ThanksMessage = "Teşekkürler, şikayetin inceleme için alındı.";
    private readonly IPostsDbContext _context;

    public ReportPostCommandHandler(IPostsDbContext context) => _context = context;

    public async Task<Result<ReportPostResponse>> Handle(ReportPostCommand request, CancellationToken cancellationToken)
    {
        // Zaten gizlenmiş gönderiye gelen şikayet de kaydedilir (moderatör kaç kişinin şikayet ettiğini görsün)
        var post = await _context.Posts.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.Id == request.PostId && p.IsActive, cancellationToken);
        if (post == null)
            return Result<ReportPostResponse>.Failure("Gönderi bulunamadı.", HttpStatusCode.NotFound);

        if (post.UserId == request.ReporterId)
            return Result<ReportPostResponse>.Failure("Kendi gönderini şikayet edemezsin.", HttpStatusCode.BadRequest);

        var alreadyReported = await _context.PostReports
            .AnyAsync(r => r.PostId == request.PostId && r.ReporterId == request.ReporterId, cancellationToken);
        if (alreadyReported)
            return Result<ReportPostResponse>.Success(new ReportPostResponse(true, ThanksMessage));

        _context.PostReports.Add(new PostReport(request.PostId, request.ReporterId, request.Reason, request.Note));

        var pendingReporters = await _context.PostReports
            .CountAsync(r => r.PostId == request.PostId && r.ResolvedAt == null, cancellationToken) + 1;
        if (pendingReporters >= BusinessRules.Moderation.AutoHideReports)
            post.Hide();

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Aynı kişiden eşzamanlı ikinci istek: tekil indeks reddetti, ilk istek zaten kaydetti
            return Result<ReportPostResponse>.Success(new ReportPostResponse(true, ThanksMessage));
        }

        return Result<ReportPostResponse>.Success(new ReportPostResponse(true, ThanksMessage));
    }
}
