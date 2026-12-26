using Combince.Modules.Posts.Core.Abstractions;
using Combince.Modules.Posts.Core.Entities;
using Combince.Modules.Posts.Core.Features.Queries.Leaderboard;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Posts.Core.Features.Themes;

/// <summary>
/// Biten bir haftanın kazananını seçer ve sonucu (rozet) kalıcı yazar.
/// - Kazanan: o hafta paylaşılmış, temanın etiketini taşıyan gönderiler arasında sıralamayla aynı kuralla 1. olan.
/// - İdempotent: hafta zaten kapandıysa mevcut sonucu döner. Aynı anda iki çağrı gelirse (arka plan servisi +
///   bir istek) PK (WeekStart) ikinciyi reddeder, ikinci çağrı yazılmış sonucu okur. Rozet asla iki kez verilmez.
/// - Yalnızca BİTMİŞ haftalar için çağrılmalı (arka plan servisi ve tema sorgusu bunu garanti eder).
/// </summary>
public class WeeklyThemeFinalizer
{
    private readonly IPostsDbContext _context;

    public WeeklyThemeFinalizer(IPostsDbContext context) => _context = context;

    public async Task<WeeklyThemeResult> FinalizeAsync(DateTime weekStartUtc, CancellationToken cancellationToken)
    {
        var existing = await _context.ThemeResults.AsNoTracking()
            .FirstOrDefaultAsync(r => r.WeekStart == weekStartUtc, cancellationToken);
        if (existing != null) return existing;

        var theme = WeeklyThemeCatalog.ForWeekStart(weekStartUtc);
        var entries = ThemeEntries(_context, theme.Tag, weekStartUtc, weekStartUtc.AddDays(7));

        int entryCount = await entries.CountAsync(cancellationToken);
        var top = await LeaderboardRanking.RankAsync(entries, 1, cancellationToken);

        WeeklyThemeResult result;
        if (top.Count == 0)
        {
            result = WeeklyThemeResult.NoWinner(weekStartUtc, theme.Tag, entryCount);
        }
        else
        {
            var winner = await _context.Posts.AsNoTracking().FirstAsync(p => p.Id == top[0].Id, cancellationToken);
            result = WeeklyThemeResult.Won(weekStartUtc, theme.Tag, winner, entryCount);
        }

        _context.ThemeResults.Add(result);
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
            return result;
        }
        catch (DbUpdateException)
        {
            // Başka bir çağrı aynı haftayı az önce kapattı: onun sonucu geçerli
            if (_context is DbContext db) db.Entry(result).State = EntityState.Detached;
            return await _context.ThemeResults.AsNoTracking().FirstAsync(r => r.WeekStart == weekStartUtc, cancellationToken);
        }
    }

    /// <summary>Temaya katılan gönderiler: hafta içinde paylaşılmış ve etiketi taşıyan (aktif) gönderiler.</summary>
    public static IQueryable<Post> ThemeEntries(IPostsDbContext context, string tag, DateTime start, DateTime end) =>
        context.Posts.AsNoTracking()
            .Where(p => p.CreatedAt >= start && p.CreatedAt < end)
            .Where(p => context.PostTags.Any(t => t.PostId == p.Id && t.Tag == tag));
}
