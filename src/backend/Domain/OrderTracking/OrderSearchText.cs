using System.Globalization;
using System.Text;

namespace KuyumSmart.Domain.OrderTracking;

/// <summary>
/// How an order is found by what was typed: letters and digits only, lower case, without marks — so "N K C", "NKC",
/// "n,k,c" and "N+K+C" are one search, and "Başak" finds "basak".
/// </summary>
/// <remarks>
/// <para>The tenant searches by the letters engraved on a piece, and customers write them every way: spaced, joined,
/// with commas or plus signs. Separators carry no meaning there, so they are dropped from both the term and the
/// order.</para>
/// <para>An order's fields are kept apart by <see cref="Separator"/>, which no folded term contains: a search never matches
/// the end of one field and the start of the next.</para>
/// <para>Lives in the Domain because <see cref="TrackedOrder"/> keeps its key current on every change, and the list
/// folds the typed term with the same function.</para>
/// </remarks>
public static class OrderSearchText
{
    public const char Separator = '|';

    /// <summary>Lower case, without marks, letters and digits only: "N, K & C" → "nkc", "İrem" → "irem", "ı" → "i".</summary>
    public static string Compact(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        // FormD splits a letter from its mark (ş → s + cedilla, İ → I + dot above) so the mark can be dropped. The dotless
        // ı has no mark to drop and is mapped by hand.
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var compact = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || !char.IsLetterOrDigit(c))
                continue;
            compact.Append(c == 'ı' ? 'i' : char.ToLowerInvariant(c));
        }

        return compact.ToString();
    }

    /// <summary>The fields, each compacted, joined by <see cref="Separator"/>; empty fields left out.</summary>
    public static string KeyOf(IEnumerable<string?> fields) =>
        string.Join(Separator, fields.Select(Compact).Where(field => field.Length > 0));
}
