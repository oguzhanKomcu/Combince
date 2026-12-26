using Combince.Modules.Posts.Core.Abstractions;
using Combince.Modules.Posts.Core.Common;
using Combince.Modules.Posts.Core.Entities;
using Combince.Shared.Core.Contracts;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Combince.Modules.Posts.Core.Features.Queries.Hashtags;

public enum HashtagSort
{
    /// <summary>Gündem: son 24 saat 3 kat, son 7 gün 1 kat ağırlıkla; eşitlikte toplam kullanım.</summary>
    Trending = 0,
    /// <summary>Tüm zamanların en çok kullanılanları.</summary>
    Popular = 1
}

/// <param name="Tag">Etiket ("kombin"), # olmadan.</param>
/// <param name="PostCount">Etiketi taşıyan aktif gönderi sayısı.</param>
/// <param name="LastDayCount">Son 24 saatte paylaşılan gönderi sayısı.</param>
/// <param name="LastWeekCount">Son 7 günde paylaşılan gönderi sayısı.</param>
public record HashtagDto(string Tag, int PostCount, int LastDayCount, int LastWeekCount);

/// <param name="Search">Önek araması ("kom" -> kombin, kombinönerisi…). Boşsa liste.</param>
/// <param name="Audience">Kadın/Erkek seçilince o kitlenin + herkese açık (unisex) gönderilerin etiketleri sayılır.</param>
public record GetHashtagsQuery(
    HashtagSort Sort = HashtagSort.Trending,
    PostAudience? Audience = null,
    string? Search = null,
    int Limit = 30) : IRequest<Result<List<HashtagDto>>>;

/// <summary>
/// Hashtag listesi kuralları:
/// - Sayılar sadece aktif gönderilerden gelir (silinen gönderinin dizin satırı silmeyle birlikte kalkar).
/// - Gündem son 7 günü tarar (CreatedAt indeksi); 7 günde hiç kullanılmayan etiket gündemde görünmez,
///   liste kısa kalırsa tüm zamanların popülerleriyle tamamlanır — Keşfet hiçbir zaman boş kalmaz.
/// - Sonuç kısa süre önbelleklenir (gündem 60 sn, popüler 5 dk): her Keşfet açılışında GROUP BY atılmaz.
/// </summary>
public class GetHashtagsQueryHandler : IRequestHandler<GetHashtagsQuery, Result<List<HashtagDto>>>
{
    private const int MaxLimit = 50;
    private readonly IPostsDbContext _context;
    private readonly IMemoryCache _cache;

    public GetHashtagsQueryHandler(IPostsDbContext context, IMemoryCache cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<Result<List<HashtagDto>>> Handle(GetHashtagsQuery request, CancellationToken cancellationToken)
    {
        int limit = Math.Clamp(request.Limit <= 0 ? 30 : request.Limit, 1, MaxLimit);
        var prefix = string.IsNullOrWhiteSpace(request.Search) ? null : TagNormalizer.NormalizeOne(request.Search);
        if (!string.IsNullOrWhiteSpace(request.Search) && prefix == null)
            return Result<List<HashtagDto>>.Success(new List<HashtagDto>()); // sadece "#" ya da sembol yazıldı

        var key = $"hashtags:{request.Sort}:{request.Audience}:{prefix}:{limit}";
        if (_cache.TryGetValue(key, out List<HashtagDto>? cached) && cached != null)
            return Result<List<HashtagDto>>.Success(cached);

        var now = DateTime.UtcNow;
        var dayAgo = now.AddDays(-1);
        var weekAgo = now.AddDays(-7);

        var rows = _context.PostTags.AsNoTracking();
        if (request.Audience is PostAudience.Women or PostAudience.Men)
            rows = rows.Where(t => t.Audience == request.Audience || t.Audience == PostAudience.Unisex);
        else if (request.Audience == PostAudience.Unisex)
            rows = rows.Where(t => t.Audience == PostAudience.Unisex);
        if (prefix != null)
            rows = rows.Where(t => t.Tag.StartsWith(prefix));

        List<HashtagDto> result;
        if (request.Sort == HashtagSort.Trending)
        {
            result = await rows
                .Where(t => t.CreatedAt >= weekAgo)
                .GroupBy(t => t.Tag)
                .Select(g => new
                {
                    Tag = g.Key,
                    Day = g.Count(x => x.CreatedAt >= dayAgo),
                    Week = g.Count()
                })
                .OrderByDescending(x => x.Day * 3 + x.Week)
                .ThenBy(x => x.Tag)
                .Take(limit)
                .Select(x => new HashtagDto(x.Tag, 0, x.Day, x.Week))
                .ToListAsync(cancellationToken);

            // Toplam sayıları tek sorguda ekle
            var names = result.Select(r => r.Tag).ToList();
            var totals = await rows.Where(t => names.Contains(t.Tag))
                .GroupBy(t => t.Tag).Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);
            result = result.Select(r => r with { PostCount = totals.GetValueOrDefault(r.Tag) })
                .OrderByDescending(r => r.LastDayCount * 3 + r.LastWeekCount).ThenByDescending(r => r.PostCount).ThenBy(r => r.Tag)
                .ToList();

            // Sessiz bir haftada liste boş kalmasın: popülerlerle tamamla
            if (result.Count < limit)
            {
                var have = result.Select(r => r.Tag).ToList();
                var fill = await PopularAsync(rows.Where(t => !have.Contains(t.Tag)), limit - result.Count, dayAgo, weekAgo, cancellationToken);
                result.AddRange(fill);
            }
        }
        else
        {
            result = await PopularAsync(rows, limit, dayAgo, weekAgo, cancellationToken);
        }

        _cache.Set(key, result, request.Sort == HashtagSort.Trending ? TimeSpan.FromSeconds(60) : TimeSpan.FromMinutes(5));
        return Result<List<HashtagDto>>.Success(result);
    }

    private static Task<List<HashtagDto>> PopularAsync(
        IQueryable<PostTag> rows, int take, DateTime dayAgo, DateTime weekAgo, CancellationToken ct) =>
        rows.GroupBy(t => t.Tag)
            .Select(g => new
            {
                Tag = g.Key,
                Total = g.Count(),
                Day = g.Count(x => x.CreatedAt >= dayAgo),
                Week = g.Count(x => x.CreatedAt >= weekAgo)
            })
            .OrderByDescending(x => x.Total)
            .ThenBy(x => x.Tag)
            .Take(take)
            .Select(x => new HashtagDto(x.Tag, x.Total, x.Day, x.Week))
            .ToListAsync(ct);
}
