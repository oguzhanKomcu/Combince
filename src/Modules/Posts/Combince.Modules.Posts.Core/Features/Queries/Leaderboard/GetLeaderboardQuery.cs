using Combince.Modules.Posts.Core.Abstractions;
using Combince.Modules.Posts.Core.Entities;
using Combince.Modules.Posts.Core.Features.Posts.Queries.GetPosts;
using Combince.Modules.Posts.Core.Features.Queries.GetPosts;
using Combince.Modules.Posts.Core.Common;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Combince.Modules.Posts.Core.Features.Queries.Leaderboard;

public enum LeaderboardPeriod
{
    /// <summary>Bugün (Türkiye saatiyle 00:00'dan beri).</summary>
    Day = 0,
    /// <summary>Bu hafta (Pazartesi 00:00'dan beri).</summary>
    Week = 1,
    /// <summary>Bu ay (ayın 1'i 00:00'dan beri).</summary>
    Month = 2
}

/// <param name="Rank">1'den başlayan sıra.</param>
/// <param name="Score">Sıralamada kullanılan ağırlıklı puan (az oylu gönderiyi ortalamaya çeker).</param>
public record LeaderboardEntryDto(int Rank, double Score, PostDto Post);

/// <param name="PeriodStart">Dönemin başladığı an (UTC).</param>
/// <param name="ResetsAt">Dönemin bitip sıralamanın sıfırlanacağı an (UTC) — uygulama geri sayım gösterir.</param>
/// <param name="MinVotes">Listeye girmek için gereken en az oy.</param>
public record LeaderboardDto(
    LeaderboardPeriod Period,
    DateTime PeriodStart,
    DateTime ResetsAt,
    int MinVotes,
    List<LeaderboardEntryDto> Entries);

public record GetLeaderboardQuery(
    LeaderboardPeriod Period = LeaderboardPeriod.Day,
    PostAudience? Audience = null,
    int Limit = 20,
    Guid? ViewerId = null) : IRequest<Result<LeaderboardDto>>;

/// <summary>
/// Günün / haftanın / ayın en iyi gönderileri.
/// Kurallar:
/// - Dönemler takvime göredir ve Türkiye saatiyle (UTC+3) başlar; dönem bitince sıralama sıfırlanır
///   (herkesin her gün yeniden şansı olsun). Gönderi o dönemde paylaşılmış olmalı.
/// - Sıralama düz ortalama değil, Bayes ortalamasıdır: (v·R + m·C) / (v + m).
///   v = oy sayısı, R = ortalama, C = ölçeğin ortası (5.5, nötr puan), m = güven eşiği (5 oy).
///   Her gönderi sanki 5 tane 5.5 almış gibi başlar; az oylu yüksek ortalama ortaya çekilir, çok oy alan kazanır.
///   Örn. 4 oyla 9 (7.06) > 2 oyla 10 (6.79). C bilerek dönem ortalaması değil: ortalama yüksekken
///   az oylu gönderiyi ödüllendirirdi ve sıra o dönemki diğer gönderilere göre oynardı.
/// - Listeye girmek için en az MinVotes oy gerekir; eşitlikte daha çok oy, sonra daha erken paylaşan önde.
/// - Sıra (id listesi) 60 sn önbelleklenir; izleyiciye özel alanlar (kendi puanı, kaydetme) her istekte doldurulur.
/// </summary>
public class GetLeaderboardQueryHandler : IRequestHandler<GetLeaderboardQuery, Result<LeaderboardDto>>
{
    public const int MaxLimit = 50;
    /// <summary>Bayes güven eşiği: bu kadar oya ulaşan gönderinin kendi ortalaması yarı ağırlık kazanır.</summary>
    public const int Confidence = 5;
    public const int MinVotes = 2;
    /// <summary>Ön kabul puanı: 1–10 ölçeğinin ortası.</summary>
    public const double Prior = 5.5;

    private static readonly TimeZoneInfo Turkey = ResolveTurkeyTimeZone();

    private readonly IPostsDbContext _context;
    private readonly PostDtoEnricher _enricher;
    private readonly IMemoryCache _cache;

    public GetLeaderboardQueryHandler(IPostsDbContext context, PostDtoEnricher enricher, IMemoryCache cache)
    {
        _context = context;
        _enricher = enricher;
        _cache = cache;
    }

    public async Task<Result<LeaderboardDto>> Handle(GetLeaderboardQuery request, CancellationToken cancellationToken)
    {
        int limit = Math.Clamp(request.Limit <= 0 ? 20 : request.Limit, 1, MaxLimit);
        var (start, end) = GetPeriodBounds(request.Period, DateTime.UtcNow);

        var key = $"leaderboard:{request.Period}:{request.Audience}:{limit}:{start:O}";
        if (!_cache.TryGetValue(key, out List<(Guid Id, double Score)>? ranked) || ranked == null)
        {
            var posts = _context.Posts.AsNoTracking().Where(p => p.CreatedAt >= start && p.CreatedAt < end);
            if (request.Audience is PostAudience.Women or PostAudience.Men)
                posts = posts.Where(p => p.Audience == request.Audience || p.Audience == PostAudience.Unisex);
            else if (request.Audience == PostAudience.Unisex)
                posts = posts.Where(p => p.Audience == PostAudience.Unisex);

            const double m = Confidence;
            const double prior = Prior;

            var rows = await posts
                .Where(p => p.TotalVotes >= MinVotes)
                .Select(p => new
                {
                    p.Id,
                    p.TotalVotes,
                    p.CreatedAt,
                    Score = (p.TotalVotes * p.AverageRating + m * prior) / (p.TotalVotes + m)
                })
                .OrderByDescending(x => x.Score)
                .ThenByDescending(x => x.TotalVotes)
                .ThenBy(x => x.CreatedAt)
                .Take(limit)
                .ToListAsync(cancellationToken);

            ranked = rows.Select(r => (r.Id, Math.Round(r.Score, 2))).ToList();
            _cache.Set(key, ranked, TimeSpan.FromSeconds(60));
        }

        var entries = new List<LeaderboardEntryDto>();
        if (ranked.Count > 0)
        {
            var ids = ranked.Select(r => r.Id).ToList();
            var postEntities = await _context.Posts.AsNoTracking().Where(p => ids.Contains(p.Id)).ToListAsync(cancellationToken);
            var dtos = (await _enricher.EnrichAsync(postEntities, request.ViewerId, cancellationToken)).ToDictionary(d => d.Id);
            int rank = 0;
            foreach (var (id, score) in ranked)
            {
                // Önbellekteki sırada olup arada silinen gönderi atlanır, sıra boşluksuz kalır
                if (dtos.TryGetValue(id, out var dto))
                    entries.Add(new LeaderboardEntryDto(++rank, score, dto));
            }
        }

        return Result<LeaderboardDto>.Success(new LeaderboardDto(request.Period, start, end, MinVotes, entries));
    }

    /// <summary>Dönemin UTC başlangıç ve bitişi (Türkiye takvimine göre).</summary>
    public static (DateTime Start, DateTime End) GetPeriodBounds(LeaderboardPeriod period, DateTime utcNow)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), Turkey).Date;
        DateTime startLocal, endLocal;
        switch (period)
        {
            case LeaderboardPeriod.Week:
                int sinceMonday = ((int)local.DayOfWeek + 6) % 7;
                startLocal = local.AddDays(-sinceMonday);
                endLocal = startLocal.AddDays(7);
                break;
            case LeaderboardPeriod.Month:
                startLocal = new DateTime(local.Year, local.Month, 1);
                endLocal = startLocal.AddMonths(1);
                break;
            default:
                startLocal = local;
                endLocal = local.AddDays(1);
                break;
        }
        return (TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(startLocal, DateTimeKind.Unspecified), Turkey),
                TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(endLocal, DateTimeKind.Unspecified), Turkey));
    }

    private static TimeZoneInfo ResolveTurkeyTimeZone()
    {
        foreach (var id in new[] { "Europe/Istanbul", "Turkey Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.CreateCustomTimeZone("TR", TimeSpan.FromHours(3), "Türkiye", "Türkiye");
    }
}
