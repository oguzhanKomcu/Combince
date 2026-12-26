using System.Globalization;
using System.Text;
using Combince.Shared.Core.Contracts;

namespace Combince.Modules.Posts.Core.Common;

/// <summary>
/// Etiket kuralları: baştaki '#' atılır, boşluklar silinir, küçük harfe çevrilir (Türkçe kültürüyle),
/// sadece harf/rakam/alt çizgi kalır, tekrarlar elenir, en fazla 10 etiket ve her biri en fazla 30 karakter.
/// </summary>
public static class TagNormalizer
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public static List<string> Normalize(IEnumerable<string>? raw)
    {
        var result = new List<string>();
        if (raw == null) return result;

        // "a,b" veya "#a #b" gibi tek string içinde gelenleri de böl
        var parts = raw.SelectMany(r => (r ?? string.Empty).Split(new[] { ',', ' ', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries));

        foreach (var part in parts)
        {
            var sb = new StringBuilder();
            foreach (var ch in part.TrimStart('#').ToLower(Tr))
                if (char.IsLetterOrDigit(ch) || ch == '_') sb.Append(ch);

            var tag = sb.ToString();
            if (tag.Length == 0) continue;
            if (tag.Length > BusinessRules.Posts.TagMaxLength) tag = tag[..BusinessRules.Posts.TagMaxLength];
            if (!result.Contains(tag)) result.Add(tag);
        }
        return result;
    }

    public static int CountRaw(IEnumerable<string>? raw) => Normalize(raw).Count;

    private static readonly System.Text.RegularExpressions.Regex HashtagInText =
        new(@"#([\p{L}\p{Nd}_]+)", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>
    /// Instagram'daki gibi: açıklamaya yazılan #etiketler de gönderinin etiketi sayılır.
    /// Önce açıkça seçilen etiketler, sonra metindekiler; tekrarlar elenir, en fazla MaxTags kadar.
    /// </summary>
    public static List<string> Merge(IEnumerable<string>? explicitTags, string? description)
    {
        var fromText = description == null
            ? Enumerable.Empty<string>()
            : HashtagInText.Matches(description).Select(m => m.Groups[1].Value);
        return Normalize((explicitTags ?? Enumerable.Empty<string>()).Concat(fromText))
            .Take(BusinessRules.Posts.MaxTags).ToList();
    }

    /// <summary>Tek bir etiketi (filtre için) normalize eder: "#Kombin" -> "kombin".</summary>
    public static string? NormalizeOne(string? tag) => Normalize(tag == null ? null : new[] { tag }).FirstOrDefault();
}
