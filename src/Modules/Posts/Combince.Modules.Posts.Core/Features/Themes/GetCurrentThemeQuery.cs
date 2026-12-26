using Combince.Modules.Posts.Core.Abstractions;
using Combince.Modules.Posts.Core.Common;
using Combince.Modules.Posts.Core.Entities;
using Combince.Modules.Posts.Core.Features.Posts.Queries.GetPosts;
using Combince.Modules.Posts.Core.Features.Queries.Leaderboard;
using Combince.Shared.Core.Contracts;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Combince.Modules.Posts.Core.Features.Themes;

/// <summary>Biten bir haftanın özeti (geçen haftanın kazananı ve rozetler için).</summary>
/// <param name="WinnerPostId">Kazanan yoksa boş. Gönderi sonradan silinmiş olabilir; görsel ve puan yine de saklıdır.</param>
public record ThemeResultDto(
    string Key,
    string Tag,
    DateTime WeekStart,
    int EntryCount,
    Guid? WinnerPostId,
    Guid? WinnerUserId,
    string? WinnerUsername,
    string? WinnerProfilePictureUrl,
    string? WinnerThumbnailUrl,
    double WinnerAverage,
    int WinnerVotes);

/// <param name="Key">Uygulamadaki başlık/açıklama çeviri anahtarı (themes.{Key}).</param>
/// <param name="Tag">Katılım etiketi: bu etiketle hafta içinde paylaşılan gönderiler yarışır.</param>
/// <param name="EndsAt">Haftanın bitip kazananın seçileceği an (UTC).</param>
/// <param name="MyEntryCount">İzleyicinin bu hafta temaya katılan gönderi sayısı.</param>
public record WeeklyThemeDto(
    string Key,
    string Tag,
    DateTime WeekStart,
    DateTime EndsAt,
    int MinVotes,
    int EntryCount,
    int MyEntryCount,
    List<LeaderboardEntryDto> Entries,
    ThemeResultDto? LastWeek);

public record GetCurrentThemeQuery(Guid? ViewerId = null) : IRequest<Result<WeeklyThemeDto>>;

/// <summary>
/// Bu haftanın teması, katılımcıların sıralaması (genel sıralamayla aynı kural) ve geçen haftanın kazananı.
/// Geçen hafta henüz kapanmadıysa (arka plan servisi daha çalışmadıysa) burada kapatılır: kullanıcı yeni haftaya
/// girdiği an kazananı görür. Sıralama 60 sn önbelleklenir; izleyiciye özel alanlar her istekte doldurulur.
/// </summary>
public class GetCurrentThemeQueryHandler : IRequestHandler<GetCurrentThemeQuery, Result<WeeklyThemeDto>>
{
    private readonly IPostsDbContext _context;
    private readonly PostDtoEnricher _enricher;
    private readonly WeeklyThemeFinalizer _finalizer;
    private readonly ThemeResultMapper _mapper;
    private readonly IMemoryCache _cache;

    public GetCurrentThemeQueryHandler(IPostsDbContext context, PostDtoEnricher enricher, WeeklyThemeFinalizer finalizer,
        ThemeResultMapper mapper, IMemoryCache cache)
    {
        _context = context;
        _enricher = enricher;
        _finalizer = finalizer;
        _mapper = mapper;
        _cache = cache;
    }

    public async Task<Result<WeeklyThemeDto>> Handle(GetCurrentThemeQuery request, CancellationToken cancellationToken)
    {
        var (theme, start, end) = WeeklyThemeCatalog.ForInstant(DateTime.UtcNow);

        var key = $"theme:{start:O}";
        if (!_cache.TryGetValue(key, out (List<(Guid Id, double Score)> Ranked, int Count) board))
        {
            var entries = WeeklyThemeFinalizer.ThemeEntries(_context, theme.Tag, start, end);
            board = (await LeaderboardRanking.RankAsync(entries, BusinessRules.Themes.MaxEntries, cancellationToken),
                     await entries.CountAsync(cancellationToken));
            _cache.Set(key, board, TimeSpan.FromSeconds(BusinessRules.Leaderboard.CacheSeconds));
        }

        var rankedEntries = new List<LeaderboardEntryDto>();
        if (board.Ranked.Count > 0)
        {
            var ids = board.Ranked.Select(r => r.Id).ToList();
            var posts = await _context.Posts.AsNoTracking().Where(p => ids.Contains(p.Id)).ToListAsync(cancellationToken);
            var dtos = (await _enricher.EnrichAsync(posts, request.ViewerId, cancellationToken)).ToDictionary(d => d.Id);
            int rank = 0;
            foreach (var (id, score) in board.Ranked)
                if (dtos.TryGetValue(id, out var dto))
                    rankedEntries.Add(new LeaderboardEntryDto(++rank, score, dto));
        }

        int mine = 0;
        if (request.ViewerId is Guid viewer)
            mine = await WeeklyThemeFinalizer.ThemeEntries(_context, theme.Tag, start, end)
                .CountAsync(p => p.UserId == viewer, cancellationToken);

        var lastWeek = await _finalizer.FinalizeAsync(start.AddDays(-7), cancellationToken);
        var lastWeekDto = (await _mapper.MapAsync(new[] { lastWeek }, cancellationToken))[0];

        return Result<WeeklyThemeDto>.Success(new WeeklyThemeDto(
            theme.Key, theme.Tag, start, end, BusinessRules.Themes.MinVotes,
            board.Count, mine, rankedEntries, lastWeekDto));
    }
}

/// <summary>Sonuç satırlarını DTO'ya çevirir: kazananın kullanıcı adı ve görselin herkese açık adresi toplu doldurulur.</summary>
public class ThemeResultMapper
{
    private readonly IUserSummaryLookup _users;
    private readonly IMediaUrlBuilder _urls;

    public ThemeResultMapper(IUserSummaryLookup users, IMediaUrlBuilder urls)
    {
        _users = users;
        _urls = urls;
    }

    public async Task<List<ThemeResultDto>> MapAsync(IReadOnlyCollection<WeeklyThemeResult> results, CancellationToken ct)
    {
        var userIds = results.Where(r => r.WinnerUserId.HasValue).Select(r => r.WinnerUserId!.Value).Distinct().ToList();
        var users = userIds.Count > 0
            ? await _users.GetSummariesAsync(userIds, ct)
            : new Dictionary<Guid, UserSummary>();

        return results.Select(r =>
        {
            UserSummary? u = r.WinnerUserId is Guid id && users.TryGetValue(id, out var s) ? s : null;
            var theme = WeeklyThemeCatalog.Themes.FirstOrDefault(t => t.Tag == r.Tag) ?? WeeklyThemeCatalog.ForWeekStart(r.WeekStart);
            return new ThemeResultDto(
                // Veritabanından türü belirsiz (Unspecified) döner; istemci yerel saat sanmasın diye UTC işaretlenir
                theme.Key, r.Tag, DateTime.SpecifyKind(r.WeekStart, DateTimeKind.Utc), r.EntryCount,
                r.WinnerPostId, r.WinnerUserId, u?.Username, u?.ProfilePictureUrl,
                _urls.ToPublicUrl(r.WinnerThumbnailUrl), r.WinnerAverage, r.WinnerVotes);
        }).ToList();
    }
}
