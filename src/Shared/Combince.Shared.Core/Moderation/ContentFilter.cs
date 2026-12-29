using System.Text;

namespace Combince.Shared.Core.Moderation;

/// <summary>
/// Kullanıcı metinlerinde (gönderi açıklaması, etiket, yorum, profil) küfür, hakaret ve cinsel içerikli
/// ifadeleri yakalar. Yaygın kaçış yollarını da tanır:
///  - büyük/küçük harf ve Türkçe karakterler: "SİKTİR", "amına" / "amina"
///  - rakam ve sembol: "s1kt1r", "@mk", "$ik"
///  - harf tekrarı: "siiiiktir", "fuuuck"
///  - harf arası ayraç: "s.i.k.t.i.r", "a m k"
///  - görünmez karakterler (sıfır genişlikli boşluk)
/// Kelime bütün olarak (ya da kökten başlayarak) eşleşir, kelimenin ortasında aranmaz:
/// "sıkıntı", "götürmek", "Nijer" gibi masum kelimeler etkilenmez.
/// </summary>
public static class ContentFilter
{
    /// <summary>İstemcinin hatayı tanıyıp kendi dilinde göstermesi için sabit kod.</summary>
    public const string ErrorCode = "CONTENT_BLOCKED";
    public const string BlockedMessage = "Metinde uygunsuz bir ifade var. Lütfen düzenleyip tekrar dene.";

    // Kelimenin tamamı bu olursa engellenir
    private static readonly string[] ExactWords =
    {
        // Türkçe
        // Kısaltmalar: "mk"/"mq" = amk, "sg" = siktir git ("oc" yok: "0C" gibi masum metinler takılırdı)
        "amk", "amq", "aq", "mk", "mq", "sg", "sktr", "amcık", "amcik", "amına", "amina", "amını", "amini",
        "sik", "sikik", "sikim", "sikiyim", "sikeyim", "sikerim", "siker", "sikem", "sikiş", "sikis",
        "göt", "götü", "götün", "götünü", "götlek", "oç", "piç",
        "ibne", "gavat", "puşt", "pust", "yarak", "yarrak", "yarram", "yarağım", "yaragim",
        "kahpe", "kaltak", "fahişe", "fahise", "orospu", "orosbu", "pezevenk", "dalyarak",
        "yavşak", "yavsak", "şerefsiz", "serefsiz",
        // İngilizce
        "fuck", "fck", "fuk", "shit", "bitch", "cunt", "asshole", "whore", "slut", "fag", "faggot",
        "nigger", "nigga", "motherfucker", "porn", "porno",
        // Diğer yaygın diller (en sık kullanılanlar): Almanca, İspanyolca, Fransızca, İtalyanca, Portekizce, Rusça, Arapça
        "scheiße", "scheisse", "arschloch", "hurensohn", "fotze", "wichser", "fick", "ficken", "fickt",
        "puta", "puto", "putas", "mierda", "pendejo", "cabrón", "cabron", "joder",
        "merde", "putain", "pute", "connard", "connasse", "salope", "enculé", "encule",
        "cazzo", "vaffanculo", "stronzo", "puttana", "troia",
        "caralho", "buceta", "foda", "fodase", "merda",
        "сука", "бля", "блять", "хуй", "пизда", "мудак", "blyat", "cyka",
        "شرموطة", "sharmouta", "sharmota"
    };

    // Kelime bunlarla başlarsa engellenir (Türkçe ekler: "siktirgit", "orospuçocuğu", "fucking")
    private static readonly string[] Prefixes =
    {
        "orospu", "orosbu", "siktir", "sikiş", "sikis", "sikeyim", "sikerim", "amına", "amina", "amınak",
        "aminak", "amcık", "amcik", "amk", "yarrağ", "yarrak", "pezevenk", "kahpe", "kaltak", "fahişe",
        "fahise", "dalyarak", "yavşak", "yavsak", "götveren", "ibne", "puşt", "piç", "sikti", "skerim", "skeyim", "avradını", "avradini", "kancık", "kancik", "sürtük", "surtuk", "taşak", "tasak", "şerefsiz", "serefsiz",
        "fuck", "motherfuck", "shit", "bitch", "cunt", "asshole", "whore", "slut", "faggot", "nigger",
        "nigga", "porn",
        "hurensohn", "arschloch", "hijodeputa", "vaffancul", "enculé", "encule",
        "бляд", "блят", "хуе", "хуё", "пизд", "ебан", "ёбан", "ебат", "ебал", "pizd"
    };

    private static readonly HashSet<string> ExactSet = new(ExactWords, StringComparer.Ordinal);

    /// <summary>Metin temizse true. Boş metin temizdir.</summary>
    public static bool IsClean(string? text) => FindBlockedTerm(text) == null;

    public static bool AreClean(IEnumerable<string>? texts) => texts == null || texts.All(IsClean);

    /// <summary>Yakalanan ilk ifadenin normalleştirilmiş hali (loglama/test için); temizse null.</summary>
    public static string? FindBlockedTerm(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        var tokens = Tokenize(Normalize(text));
        foreach (var token in tokens.Concat(JoinSpelledOut(tokens)))
        {
            foreach (var candidate in Candidates(token))
            {
                if (ExactSet.Contains(candidate)) return candidate;
                foreach (var prefix in Prefixes)
                    if (candidate.StartsWith(prefix, StringComparison.Ordinal)) return candidate;
            }
        }
        return null;
    }

    /// <summary>Küçük harfe çevirir (İngilizce "I" da "i" olur), görünmez karakterleri atar, rakam/sembolleri harfe çevirir.</summary>
    private static string Normalize(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var raw in text.Normalize(NormalizationForm.FormC))
        {
            var c = raw switch
            {
                'İ' or 'I' => 'i',
                '\u200B' or '\u200C' or '\u200D' or '\u2060' or '\uFEFF' or '\u00AD' => '\0',
                _ => char.ToLowerInvariant(raw)
            };
            if (c != '\0') sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>Kelimelere böler. Rakam/sembol harflerle aynı kelimedeyse harf sayılır ("s1kt1r"), tek başına sayıysa ("2024") atılır.</summary>
    private static List<string> Tokenize(string text)
    {
        var tokens = new List<string>();
        var current = new StringBuilder();
        var hasLetter = false;

        void Flush()
        {
            if (current.Length > 0 && hasLetter) tokens.Add(Leet(current.ToString()));
            current.Clear();
            hasLetter = false;
        }

        foreach (var c in text)
        {
            if (char.IsLetter(c)) { current.Append(c); hasLetter = true; }
            else if (IsLeetChar(c)) current.Append(c);
            else Flush();
        }
        Flush();
        return tokens;
    }

    private static bool IsLeetChar(char c) => c is '0' or '1' or '3' or '4' or '5' or '7' or '@' or '$' or '€';

    private static string Leet(string token)
    {
        var sb = new StringBuilder(token.Length);
        foreach (var c in token)
        {
            sb.Append(c switch
            {
                '0' => 'o',
                '1' => 'i',
                '3' or '€' => 'e',
                '4' or '@' => 'a',
                '5' or '$' => 's',
                '7' => 't',
                _ => c
            });
        }
        return sb.ToString();
    }

    /// <summary>"s i k t i r" / "a.m.k" gibi tek harfli kelime dizilerini birleştirir.</summary>
    private static IEnumerable<string> JoinSpelledOut(List<string> tokens)
    {
        var run = new StringBuilder();
        var count = 0;
        foreach (var token in tokens.Append(string.Empty))
        {
            if (token.Length == 1)
            {
                run.Append(token);
                count++;
                continue;
            }
            if (count >= 2) yield return run.ToString();
            run.Clear();
            count = 0;
        }
    }

    /// <summary>Kelimenin kendisi, tekrarlı harfleri teke indirilmiş hali ve ikiye indirilmiş hali ("yarraaak", "niggger").</summary>
    private static IEnumerable<string> Candidates(string token)
    {
        yield return token;
        var single = Collapse(token, 1);
        if (single != token) yield return single;
        var dbl = Collapse(token, 2);
        if (dbl != token && dbl != single) yield return dbl;
    }

    private static string Collapse(string token, int maxRun)
    {
        var sb = new StringBuilder(token.Length);
        var run = 0;
        for (var i = 0; i < token.Length; i++)
        {
            run = i > 0 && token[i] == token[i - 1] ? run + 1 : 1;
            if (run <= maxRun) sb.Append(token[i]);
        }
        return sb.ToString();
    }
}
