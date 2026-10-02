using System.Globalization;
using System.Text;

namespace KuyumSmart.Application.Common.Extensions;

public static class StringExtensions
{
    /// <summary>Clamps a string to <paramref name="maxLength"/> characters. Returns <see cref="string.Empty"/> for null/empty input.</summary>
    public static string Truncate(this string? value, int maxLength) =>
        string.IsNullOrEmpty(value) ? string.Empty : value[..Math.Min(value.Length, maxLength)];

    /// <summary>
    /// Trims the string, returning <c>null</c> when it is null, empty, or whitespace.
    /// Normalises optional text fields (names, descriptions, barcodes) before persisting.
    /// </summary>
    public static string? TrimToNull(this string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Lower case without diacritics: "Başak" → "basak", "İrem" → "irem", "Ahıska" → "ahiska".</summary>
    public static string FoldDiacritics(this string value)
    {
        // FormD splits a letter from its mark (ş → s + cedilla, İ → I + dot above) so the mark can be dropped. The
        // dotless ı is a letter of its own with no mark to drop, so it is mapped by hand.
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var folded = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;
            folded.Append(c == 'ı' ? 'i' : char.ToLowerInvariant(c));
        }

        return folded.ToString();
    }

    /// <summary>The ASCII digits of the string, in order — "(0532) 111 22 33" → "05321112233". Empty for null.</summary>
    public static string DigitsOnly(this string? value) => string.Concat((value ?? string.Empty).Where(char.IsAsciiDigit));
}
