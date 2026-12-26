using Combince.Modules.Posts.Core.Features.Queries.Leaderboard;

namespace Combince.Modules.Posts.Core.Features.Themes;

/// <summary>Bir haftanın teması: Key uygulamadaki başlık/açıklama çevirisinin anahtarı, Tag katılım etiketi.</summary>
public record WeeklyTheme(string Key, string Tag);

/// <summary>
/// Haftalık temalar: genel (her türlü fotoğraf/video), sabit bir listeden sırayla döner.
/// Hangi haftanın hangi tema olduğu hesapla bulunur (yönetim paneli ya da veritabanı gerekmez):
/// referans Pazartesi'den bu yana geçen hafta sayısı mod tema sayısı. Liste yalnızca SONUNA eklenerek büyütülmeli,
/// yoksa geçmiş haftaların teması kayar (biten haftaların sonucu WeeklyThemeResult'ta etiketiyle saklı, o bozulmaz).
/// Başlık ve açıklamalar uygulamanın dil dosyalarında (themes.{Key}) durur.
/// </summary>
public static class WeeklyThemeCatalog
{
    public static readonly IReadOnlyList<WeeklyTheme> Themes = new[]
    {
        new WeeklyTheme("window", "pencereden"),
        new WeeklyTheme("sunset", "günbatımı"),
        new WeeklyTheme("street", "sokaktan"),
        new WeeklyTheme("colorful", "rengarenk"),
        new WeeklyTheme("blackwhite", "siyahbeyaz"),
        new WeeklyTheme("pets", "patilidostlar"),
        new WeeklyTheme("table", "sofradan"),
        new WeeklyTheme("outfit", "haftanınkombini"),
        new WeeklyTheme("reflection", "yansıma"),
        new WeeklyTheme("nature", "doğada"),
        new WeeklyTheme("night", "geceışıkları"),
        new WeeklyTheme("minimal", "minimal"),
    };

    /// <summary>Referans hafta: 5 Ocak 2026 Pazartesi (Türkiye saatiyle).</summary>
    private static readonly DateTime ReferenceWeekStartUtc = new(2026, 1, 4, 21, 0, 0, DateTimeKind.Utc);

    /// <summary>Verilen anın içinde olduğu hafta: tema ve UTC sınırları.</summary>
    public static (WeeklyTheme Theme, DateTime Start, DateTime End) ForInstant(DateTime utcNow)
    {
        var (start, end) = GetLeaderboardQueryHandler.GetPeriodBounds(LeaderboardPeriod.Week, utcNow);
        return (ForWeekStart(start), start, end);
    }

    public static WeeklyTheme ForWeekStart(DateTime weekStartUtc)
    {
        int weeks = (int)Math.Floor((weekStartUtc - ReferenceWeekStartUtc).TotalDays / 7.0 + 0.01);
        int index = ((weeks % Themes.Count) + Themes.Count) % Themes.Count;
        return Themes[index];
    }
}
