using System.Globalization;
using System.Text;

namespace KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

/// <summary>What the shop typed into the search box, made into a question ikas can answer.</summary>
/// <remarks>
/// <para><b>Measured against the live store, 2026-10-01.</b> ikas matches a folded, lower-case text and any part of a
/// word: "basak" and "BASAK" find "Başak", "kunal" finds "Kunalı", and the order number, the e-mail and the phone are
/// searched too. But it does not fold what it is sent — "Başak", "Kunalı" and "Çiğdem" found nothing — and two words
/// never match together: "basak kunali" found nothing either.</para>
/// <para>So the text is folded here, and of several words ikas is asked for one — the client picks the word in the
/// fewest orders — while the others are matched on this side against the order number, the names, the phone and the
/// e-mail.</para>
/// </remarks>
internal sealed class IkasSearchText
{
    private IkasSearchText(IReadOnlyList<string> words) => Words = words;

    /// <summary>The distinct words, folded, in the order typed.</summary>
    public IReadOnlyList<string> Words { get; }

    /// <summary>More than one word: ikas answers for one of them, and the rest are matched here.</summary>
    public bool NeedsLocalMatch => Words.Count > 1;

    /// <summary>The search, or null when nothing searchable was typed.</summary>
    public static IkasSearchText? Parse(string? typed)
    {
        if (string.IsNullOrWhiteSpace(typed))
            return null;

        // "#3943" is how an order number is written on every screen, ikas's included; ikas stores the digits.
        var words = Fold(typed.Replace("#", " ", StringComparison.Ordinal))
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return words.Count == 0 ? null : new IkasSearchText(words);
    }

    /// <summary>Lower case without diacritics: "Başak" → "basak", "İrem" → "irem", "Ahıska" → "ahiska".</summary>
    public static string Fold(string text)
    {
        // FormD splits a letter from its mark (ş → s + cedilla, İ → I + dot above) so the mark can be dropped. The
        // dotless ı is a letter of its own with no mark to drop, so it is mapped by hand.
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var folded = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;
            folded.Append(c == 'ı' ? 'i' : char.ToLowerInvariant(c));
        }

        return folded.ToString();
    }

    /// <summary>
    /// Whether an order ikas returned for <paramref name="sent"/> also carries every other word. ikas found the sent
    /// word itself, perhaps somewhere this side never reads, so that one is not checked again.
    /// </summary>
    public bool Matches(string sent, params ReadOnlySpan<string?> fields)
    {
        var haystack = new StringBuilder();
        foreach (var field in fields)
            haystack.Append(field).Append(' ');

        var text = Fold(haystack.ToString());
        return Words.All(word => word == sent || text.Contains(word, StringComparison.Ordinal));
    }

    /// <summary>
    /// How plainly an order shows what was typed — lowest first. A number typed is first of all an order number:
    /// "4545" puts order #4545 above every phone that holds 4545. Then a number the word is part of, the customer's
    /// name, the e-mail, the phone; and last a match ikas made somewhere this side does not read.
    /// </summary>
    public int Rank(string? orderNumber, string? name, string? email, string? phone)
    {
        var number = Fold(orderNumber ?? string.Empty);
        if (Words.Any(word => word == number))
            return 0;

        string?[] fields = [orderNumber, name, email, phone];
        for (var i = 0; i < fields.Length; i++)
        {
            var field = Fold(fields[i] ?? string.Empty);
            if (Words.Any(word => field.Contains(word, StringComparison.Ordinal)))
                return i + 1;
        }

        return fields.Length + 1;
    }
}
