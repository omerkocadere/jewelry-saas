using System.Globalization;
using System.Text;

namespace KuyumSmart.Domain.Common;

/// <summary>How a name is read with its case and marks set aside: one reading of Turkish letters for every search box.</summary>
/// <remarks>
/// In the Domain because an entity keeps a key of its name folded this way on every change (<c>Counterparty.NameSearchKey</c>,
/// <c>CounterpartyTag.NameKey</c>), and the term a user types is folded with the same function.
/// </remarks>
public static class TextFolding
{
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
}
