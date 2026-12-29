using System.Net;
using Combince.Modules.Posts.Core.Abstractions;
using Combince.Modules.Posts.Core.Common;
using Combince.Modules.Posts.Core.Entities;
using Combince.Shared.Core.Contracts;
using Combince.Shared.Core.Events.Modules.Post;
using Combince.Shared.Core.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Posts.Core.Features.Moderation;

public record ReportReasonCount(ReportReason Reason, int Count);

/// <summary>İnceleme listesindeki bir gönderi: kaç kişi neden şikayet etti, şu an gizli mi.</summary>
public record ReportedPostDto(
    Guid PostId,
    Guid AuthorId,
    string Description,
    List<string> Tags,
    string MediaUrl,
    string? ThumbnailUrl,
    bool IsVideo,
    bool IsHidden,
    int ReportCount,
    List<ReportReasonCount> Reasons,
    List<string> Notes,
    DateTime FirstReportedAt);

/// <summary>Bekleyen şikayeti olan gönderiler, en çok şikayet edilen önce.</summary>
public record GetReportQueueQuery(int Page = 1, int PageSize = 20) : IRequest<Result<List<ReportedPostDto>>>;

public class GetReportQueueQueryHandler : IRequestHandler<GetReportQueueQuery, Result<List<ReportedPostDto>>>
{
    private readonly IPostsDbContext _context;
    private readonly IMediaUrlBuilder _urls;

    public GetReportQueueQueryHandler(IPostsDbContext context, IMediaUrlBuilder urls)
    {
        _context = context;
        _urls = urls;
    }

    public async Task<Result<List<ReportedPostDto>>> Handle(GetReportQueueQuery request, CancellationToken cancellationToken)
    {
        var page = Math.Max(1, request.Page);
        var size = Math.Clamp(request.PageSize, 1, BusinessRules.Moderation.QueueMaxPageSize);

        var pending = await _context.PostReports.AsNoTracking()
            .Where(r => r.ResolvedAt == null)
            .GroupBy(r => r.PostId)
            .Select(g => new { PostId = g.Key, Count = g.Count(), First = g.Min(r => r.CreatedAt) })
            .OrderByDescending(g => g.Count).ThenBy(g => g.First)
            .Skip((page - 1) * size).Take(size)
            .ToListAsync(cancellationToken);
        if (pending.Count == 0) return Result<List<ReportedPostDto>>.Success(new());

        var ids = pending.Select(p => p.PostId).ToList();
        var posts = await _context.Posts.IgnoreQueryFilters().AsNoTracking()
            .Where(p => ids.Contains(p.Id) && p.IsActive)
            .ToDictionaryAsync(p => p.Id, cancellationToken);
        var reports = await _context.PostReports.AsNoTracking()
            .Where(r => r.ResolvedAt == null && ids.Contains(r.PostId))
            .ToListAsync(cancellationToken);
        var byPost = reports.GroupBy(r => r.PostId).ToDictionary(g => g.Key, g => g.ToList());

        var result = pending
            .Where(p => posts.ContainsKey(p.PostId))
            .Select(p =>
            {
                var post = posts[p.PostId];
                var items = byPost.GetValueOrDefault(p.PostId) ?? new();
                return new ReportedPostDto(
                    post.Id, post.UserId, post.Description, post.Tags,
                    _urls.ToPublicUrl(post.MediaUrl)!, _urls.ToPublicUrl(post.ThumbnailUrl), post.IsVideo, post.IsHidden,
                    p.Count,
                    items.GroupBy(r => r.Reason).Select(g => new ReportReasonCount(g.Key, g.Count())).OrderByDescending(r => r.Count).ToList(),
                    items.Where(r => r.Note != null).OrderBy(r => r.CreatedAt).Select(r => r.Note!).ToList(),
                    DateTime.SpecifyKind(p.First, DateTimeKind.Utc));
            })
            .ToList();
        return Result<List<ReportedPostDto>>.Success(result);
    }
}

/// <summary>Moderatör kararı: Kept = gönderi geri açılır, Removed = gönderi silinir. Bekleyen şikayetlerin hepsi kapanır.</summary>
public record ResolveReportsCommand(Guid PostId, ReportDecision Decision) : IRequest<Result<Unit>>;

public record ResolveReportsRequest(ReportDecision Decision);

public class ResolveReportsCommandHandler : IRequestHandler<ResolveReportsCommand, Result<Unit>>
{
    private readonly IPostsDbContext _context;

    public ResolveReportsCommandHandler(IPostsDbContext context) => _context = context;

    public async Task<Result<Unit>> Handle(ResolveReportsCommand request, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(request.Decision))
            return Result<Unit>.Failure("Geçersiz karar.", HttpStatusCode.BadRequest);

        var post = await _context.Posts.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.Id == request.PostId && p.IsActive, cancellationToken);
        if (post == null)
            return Result<Unit>.Failure("Gönderi bulunamadı.", HttpStatusCode.NotFound);

        var reports = await _context.PostReports
            .Where(r => r.PostId == request.PostId && r.ResolvedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var report in reports) report.Resolve(request.Decision);

        if (request.Decision == ReportDecision.Kept)
        {
            post.Unhide();
        }
        else
        {
            post.SoftDelete();
            // Normal silmeyle aynı: yorum/puan/kayıt temizliği diğer modüllerde bu olayla yapılır
            _context.AddIntegrationEvent(new PostDeletedIntegrationEvent(post.Id, post.DeletedAt ?? DateTime.UtcNow));
        }

        await _context.SaveChangesAsync(cancellationToken);
        return Result<Unit>.Success(Unit.Value);
    }
}
