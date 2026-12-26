using Combince.Modules.PostComments.Core.Abstractions;
using Combince.Modules.PostComments.Core.Common;
using Combince.Modules.PostComments.Core.Entities;
using Combince.Shared.Core.Contracts;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.PostComments.Core.Features.Comments.Queries.GetPostComments;

/// <summary>Yorum satırını çizmek için gereken her şey: yazar adı/avatarı ve "ben beğendim mi" dahil. İstemci ek istek atmaz.</summary>
public record CommentDto(
    Guid CommentId,
    Guid UserId,
    string Content,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    int LikeCount = 0,
    int ReplyCount = 0,
    Guid? ParentCommentId = null)
{
    public string? Username { get; init; }
    public string? FullName { get; init; }
    public string? ProfilePictureUrl { get; init; }
    public bool IsLikedByMe { get; init; }
    public bool IsEdited => UpdatedAt.HasValue;
    public bool IsMine { get; init; }
}

public record GetPostCommentsQuery(Guid PostId, int PageNumber = 1, int PageSize = 10, Guid? ViewerId = null) : IRequest<Result<List<CommentDto>>>;

/// <summary>Bir yorumun yanıtları: eskiden yeniye (konuşma akışı).</summary>
public record GetCommentRepliesQuery(Guid CommentId, int PageNumber = 1, int PageSize = 10, Guid? ViewerId = null, Guid? PostId = null) : IRequest<Result<List<CommentDto>>>;

public class GetPostCommentsQueryValidator : AbstractValidator<GetPostCommentsQuery>
{
    public GetPostCommentsQueryValidator()
    {
        RuleFor(x => x.PostId).NotEmpty().WithMessage("Kombin kimliği zorunludur.");
        RuleFor(x => x.PageNumber).GreaterThan(0).WithMessage("Sayfa numarası 0'dan büyük olmalı.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, BusinessRules.Comments.MaxPageSize)
            .WithMessage($"Sayfa boyutu 1 ile {BusinessRules.Comments.MaxPageSize} arasında olmalı.");
    }
}

public class GetCommentRepliesQueryValidator : AbstractValidator<GetCommentRepliesQuery>
{
    public GetCommentRepliesQueryValidator()
    {
        RuleFor(x => x.CommentId).NotEmpty();
        RuleFor(x => x.PageNumber).GreaterThan(0).WithMessage("Sayfa numarası 0'dan büyük olmalı.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, BusinessRules.Comments.MaxPageSize)
            .WithMessage($"Sayfa boyutu 1 ile {BusinessRules.Comments.MaxPageSize} arasında olmalı.");
    }
}

public class GetPostCommentsQueryHandler :
    IRequestHandler<GetPostCommentsQuery, Result<List<CommentDto>>>,
    IRequestHandler<GetCommentRepliesQuery, Result<List<CommentDto>>>
{
    private readonly IPostCommentsDbContext _context;
    private readonly IUserSummaryLookup _users;

    public GetPostCommentsQueryHandler(IPostCommentsDbContext context, IUserSummaryLookup users)
    {
        _context = context;
        _users = users;
    }

    public Task<Result<List<CommentDto>>> Handle(GetPostCommentsQuery request, CancellationToken cancellationToken)
    {
        var query = _context.Comments.AsNoTracking()
            .Where(c => c.PostId == request.PostId && c.ParentCommentId == null)
            .OrderByDescending(c => c.CreatedAt);
        return LoadAsync(query, request.PageNumber, request.PageSize, request.ViewerId, cancellationToken);
    }

    public Task<Result<List<CommentDto>>> Handle(GetCommentRepliesQuery request, CancellationToken cancellationToken)
    {
        var query = _context.Comments.AsNoTracking()
            .Where(c => c.ParentCommentId == request.CommentId && (request.PostId == null || c.PostId == request.PostId))
            .OrderBy(c => c.CreatedAt);
        return LoadAsync(query, request.PageNumber, request.PageSize, request.ViewerId, cancellationToken);
    }

    private async Task<Result<List<CommentDto>>> LoadAsync(IQueryable<Comment> ordered, int page, int pageSize, Guid? viewerId, CancellationToken ct)
    {
        var rows = await ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new
            {
                Comment = c,
                ReplyCount = _context.Comments.Count(r => r.ParentCommentId == c.Id)
            })
            .ToListAsync(ct);

        if (rows.Count == 0) return Result<List<CommentDto>>.Success(new List<CommentDto>());

        var ids = rows.Select(r => r.Comment.Id).ToList();
        var likedByMe = viewerId.HasValue
            ? (await _context.CommentLikes.AsNoTracking()
                .Where(l => l.UserId == viewerId.Value && ids.Contains(l.CommentId))
                .Select(l => l.CommentId).ToListAsync(ct)).ToHashSet()
            : new HashSet<Guid>();

        var authors = await _users.GetSummariesAsync(rows.Select(r => r.Comment.UserId).Distinct().ToList(), ct);

        var list = rows.Select(r =>
        {
            var c = r.Comment;
            authors.TryGetValue(c.UserId, out var a);
            return new CommentDto(c.Id, c.UserId, c.Content, c.CreatedAt, c.UpdatedAt, c.LikeCount, r.ReplyCount, c.ParentCommentId)
            {
                Username = a?.Username,
                FullName = a?.FullName,
                ProfilePictureUrl = a?.ProfilePictureUrl,
                IsLikedByMe = likedByMe.Contains(c.Id),
                IsMine = viewerId.HasValue && viewerId.Value == c.UserId
            };
        }).ToList();

        return Result<List<CommentDto>>.Success(list);
    }
}
