using Combince.Modules.Social.Core.Abstractions;
using Combince.Modules.Social.Core.Common;
using Combince.Modules.Social.Core.Entities;
using Combince.Shared.Core.Contracts;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Social.Core.Features.Notifications;

public record NotificationDto(
    Guid Id,
    NotificationType Type,
    Guid ActorId,
    string? ActorUsername,
    string? ActorAvatarUrl,
    Guid? PostId,
    Guid? CommentId,
    double? Score,
    string? Preview,
    DateTime CreatedAt,
    bool IsRead);

public record NotificationPage(IReadOnlyList<NotificationDto> Items, int UnreadCount, bool HasMore);

// ── Liste ───────────────────────────────────────────────────────────────────

public record GetNotificationsQuery(Guid UserId, int Page = 1, int PageSize = 20) : IRequest<Result<NotificationPage>>;

public class GetNotificationsQueryHandler : IRequestHandler<GetNotificationsQuery, Result<NotificationPage>>
{
    private const int MaxPageSize = 50;
    private readonly ISocialDbContext _db;
    private readonly IUserSummaryLookup _users;

    public GetNotificationsQueryHandler(ISocialDbContext db, IUserSummaryLookup users)
    {
        _db = db;
        _users = users;
    }

    public async Task<Result<NotificationPage>> Handle(GetNotificationsQuery request, CancellationToken ct)
    {
        var page = Math.Max(1, request.Page);
        var size = Math.Clamp(request.PageSize, 1, MaxPageSize);

        // Bir fazlasını çek: sonraki sayfa var mı, COUNT(*) atmadan anlaşılır
        var rows = await _db.Notifications.AsNoTracking()
            .Where(n => n.RecipientId == request.UserId)
            .OrderByDescending(n => n.CreatedAt)
            .Skip((page - 1) * size)
            .Take(size + 1)
            .ToListAsync(ct);

        var hasMore = rows.Count > size;
        if (hasMore) rows.RemoveAt(rows.Count - 1);

        var actors = await _users.GetSummariesAsync(rows.Select(r => r.ActorId).Distinct().ToList(), ct);
        var unread = await _db.Notifications.CountAsync(n => n.RecipientId == request.UserId && n.ReadAt == null, ct);

        var items = rows.Select(n =>
        {
            actors.TryGetValue(n.ActorId, out var actor);
            return new NotificationDto(n.Id, n.Type, n.ActorId, actor?.Username, actor?.ProfilePictureUrl,
                n.PostId, n.CommentId, n.Score, n.Preview, n.CreatedAt, n.ReadAt != null);
        }).ToList();

        return Result<NotificationPage>.Success(new NotificationPage(items, unread, hasMore));
    }
}

// ── Okunmamış sayısı (uygulama ikonundaki rozet) ─────────────────────────────

public record GetUnreadNotificationCountQuery(Guid UserId) : IRequest<Result<int>>;

public class GetUnreadNotificationCountQueryHandler : IRequestHandler<GetUnreadNotificationCountQuery, Result<int>>
{
    private readonly ISocialDbContext _db;
    public GetUnreadNotificationCountQueryHandler(ISocialDbContext db) => _db = db;

    public async Task<Result<int>> Handle(GetUnreadNotificationCountQuery request, CancellationToken ct) =>
        Result<int>.Success(await _db.Notifications.CountAsync(n => n.RecipientId == request.UserId && n.ReadAt == null, ct));
}

// ── Okundu işaretle ──────────────────────────────────────────────────────────

/// <param name="Ids">Boşsa kullanıcının tüm bildirimleri okundu olur. Başkasının bildirimi asla etkilenmez.</param>
public record MarkNotificationsReadCommand(Guid UserId, IReadOnlyList<Guid>? Ids) : IRequest<Result<int>>;

public class MarkNotificationsReadCommandHandler : IRequestHandler<MarkNotificationsReadCommand, Result<int>>
{
    private readonly ISocialDbContext _db;
    public MarkNotificationsReadCommandHandler(ISocialDbContext db) => _db = db;

    public async Task<Result<int>> Handle(MarkNotificationsReadCommand request, CancellationToken ct)
    {
        var query = _db.Notifications.Where(n => n.RecipientId == request.UserId && n.ReadAt == null);
        if (request.Ids is { Count: > 0 })
        {
            var ids = request.Ids.Take(500).ToList();
            query = query.Where(n => ids.Contains(n.Id));
        }

        var now = DateTime.UtcNow;
        var updated = await query.ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), ct);
        return Result<int>.Success(updated);
    }
}
