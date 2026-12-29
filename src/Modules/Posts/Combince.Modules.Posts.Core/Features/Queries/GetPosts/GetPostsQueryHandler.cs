using Combince.Modules.Posts.Core.Abstractions;
using Combince.Modules.Posts.Core.Common;
using Combince.Modules.Posts.Core.Entities;
using Combince.Modules.Posts.Core.Features.Queries.GetPosts;
using Combince.Shared.Core.Contracts;
using MediatR;
using Microsoft.EntityFrameworkCore;
using System.Net;

namespace Combince.Modules.Posts.Core.Features.Posts.Queries.GetPosts;

public class GetPostsQueryHandler :
    IRequestHandler<GetPostsQuery, Result<PagedList<PostDto>>>,
    IRequestHandler<GetPostByIdQuery, Result<PostDto>>
{
    private readonly IPostsDbContext _context;
    private readonly PostDtoEnricher _enricher;

    public GetPostsQueryHandler(IPostsDbContext context, PostDtoEnricher enricher)
    {
        _context = context;
        _enricher = enricher;
    }

    public async Task<Result<PagedList<PostDto>>> Handle(GetPostsQuery request, CancellationToken cancellationToken)
    {
        int page = Math.Max(1, request.Page);
        int pageSize = Math.Clamp(request.PageSize <= 0 ? 10 : request.PageSize, 1, BusinessRules.Posts.FeedMaxPageSize);

        var query = _context.Posts.AsNoTracking();

        if (request.AuthorId.HasValue)
            query = query.Where(p => p.UserId == request.AuthorId.Value);

        // Kullanıcının şikayet ettiği gönderiler ona bir daha gösterilmez (moderatör kararını beklemeden)
        if (request.ViewerId is { } viewer)
            query = query.Where(p => !_context.PostReports.Any(r => r.PostId == p.Id && r.ReporterId == viewer));

        var tag = TagNormalizer.NormalizeOne(request.Tag);
        if (tag != null)
            query = query.Where(p => _context.PostTags.Any(t => t.Tag == tag && t.PostId == p.Id));

        if (request.Since.HasValue)
        {
            var since = request.Since.Value.Kind == DateTimeKind.Local ? request.Since.Value.ToUniversalTime() : request.Since.Value;
            query = query.Where(p => p.CreatedAt >= since);
        }

        if (request.Audience is PostAudience.Women or PostAudience.Men)
            query = query.Where(p => p.Audience == request.Audience || p.Audience == PostAudience.Unisex);
        else if (request.Audience == PostAudience.Unisex)
            query = query.Where(p => p.Audience == PostAudience.Unisex);

        int totalCount = await query.CountAsync(cancellationToken);

        var posts = await query
            .OrderByDescending(p => p.CreatedAt)
            .ThenByDescending(p => p.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var dtos = await _enricher.EnrichAsync(posts, request.ViewerId, cancellationToken);
        return Result<PagedList<PostDto>>.Success(new PagedList<PostDto>(dtos, page, pageSize, totalCount));
    }

    public async Task<Result<PostDto>> Handle(GetPostByIdQuery request, CancellationToken cancellationToken)
    {
        var post = await _context.Posts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.PostId, cancellationToken);
        if (post == null)
            return Result<PostDto>.Failure("Kombin bulunamadı.", HttpStatusCode.NotFound);

        var dtos = await _enricher.EnrichAsync(new List<Post> { post }, request.ViewerId, cancellationToken);
        return Result<PostDto>.Success(dtos[0]);
    }
}

/// <summary>
/// Bir sayfa postu diğer modüllerden gelen verilerle TOPLU olarak (sayfa başına en fazla 3 sorgu, post başına 0) zenginleştirir.
/// Sayaçlar (ortalama, oy sayısı, yorum sayısı) postun üstünde hazır durur; olaylarla güncellenir, okuma anında sayılmaz.
/// </summary>
public class PostDtoEnricher
{
    private readonly IMediaUrlBuilder _urls;
    private readonly IUserSummaryLookup _users;
    private readonly IUserRatingLookup _ratings;
    private readonly ISavedPostLookup _saved;

    public PostDtoEnricher(IMediaUrlBuilder urls, IUserSummaryLookup users, IUserRatingLookup ratings,
        ISavedPostLookup saved)
    {
        _urls = urls;
        _users = users;
        _ratings = ratings;
        _saved = saved;
    }

    public async Task<List<PostDto>> EnrichAsync(List<Post> posts, Guid? viewerId, CancellationToken ct)
    {
        if (posts.Count == 0) return new List<PostDto>();

        var postIds = posts.Select(p => p.Id).ToList();
        var authorIds = posts.Select(p => p.UserId).Distinct().ToList();

        // Lookup'lar farklı DbContext'ler kullandığı için sıralı çalıştırıyoruz (her biri tek, indeksli sorgu)
        var authors = await _users.GetSummariesAsync(authorIds, ct);
        IReadOnlyDictionary<Guid, double> myScores = new Dictionary<Guid, double>();
        IReadOnlySet<Guid> saved = new HashSet<Guid>();
        if (viewerId.HasValue)
        {
            myScores = await _ratings.GetUserScoresAsync(viewerId.Value, postIds, ct);
            saved = await _saved.GetSavedPostIdsAsync(viewerId.Value, postIds, ct);
        }

        return posts.Select(p =>
        {
            authors.TryGetValue(p.UserId, out var author);
            var mediaUrl = _urls.ToPublicUrl(p.MediaUrl) ?? string.Empty;
            var thumb = _urls.ToPublicUrl(p.ThumbnailUrl) ?? (p.IsVideo ? string.Empty : mediaUrl);

            return new PostDto(p.Id, p.UserId, p.Description, mediaUrl, thumb, p.IsVideo, p.Tags,
                p.AverageRating, p.TotalVotes, p.CreatedAt)
            {
                Width = p.MediaWidth,
                Height = p.MediaHeight,
                PlaceholderColor = p.PlaceholderColor,
                DurationSeconds = p.DurationSeconds,
                Audience = p.Audience,
                Username = author?.Username,
                FullName = author?.FullName,
                UserAvatarUrl = author?.ProfilePictureUrl,
                CommentsCount = p.CommentCount,
                MyRating = myScores.TryGetValue(p.Id, out var s) ? s : null,
                IsSaved = saved.Contains(p.Id),
                IsOwner = viewerId.HasValue && viewerId.Value == p.UserId
            };
        }).ToList();
    }
}
