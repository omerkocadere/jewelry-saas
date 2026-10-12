using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>A name reduced to what two spellings of it share: Turkish letters folded, case and punctuation gone, words sorted.</summary>
/// <remarks>
/// <para>"Mehmet Yılmaz", "YILMAZ MEHMET" and "mehmet yilmaz" are one key. MASAK writes the same person with and without
/// Turkish letters and puts the surname first on half the rows; the counter types it however it is said.</para>
/// <para>Equality of keys is the whole comparison — no distance, no "close enough". A name is a weak handle on a person
/// (hundreds share one), so it is compared at all only with entries that carry nothing better (see
/// <see cref="FreezeListIndex"/>), and there an exact name is what MASAK's guide calls a match.</para>
/// </remarks>
public static partial class NameKeys
{
    public static string Of(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return string.Empty;

        var words = NotALetterOrDigit().Split(Fold(name)).Where(word => word.Length > 0).Order(StringComparer.Ordinal);
        return string.Join(' ', words);
    }

    /// <summary>Upper-case ASCII where Turkish has a letter of its own: İ/ı → I, Ş → S, Ğ → G, Ü → U, Ö → O, Ç → C.</summary>
    public static string Fold(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;
            builder.Append(c == 'ı' ? 'i' : c);
        }

        return builder.ToString().ToUpperInvariant();
    }

    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex NotALetterOrDigit();
}
