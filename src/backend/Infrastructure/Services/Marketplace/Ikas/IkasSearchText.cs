using System.Globalization;
using System.Text;
using KuyumSmart.Application.Marketplace.Ikas.Common;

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
    /// How plainly an order ikas returned for <paramref name="sent"/> shows what was typed — lowest first — or null when it
    /// lacks one of the other words. ikas found the sent word itself, perhaps somewhere this side never reads, so that one
    /// is not checked again. A number typed is first of all an order number: "4545" puts order #4545 above every phone
    /// that holds 4545. Then a number the word is part of, the customer's name, the e-mail, the phone; and last a match
    /// ikas made somewhere this side does not read.
    /// </summary>
    public int? Rank(string sent, string? orderNumber, string? name, string? email, string? phone)
    {
        // Each field folded once, for the match and the rank alike.
        string[] fields =
        [
            Fold(orderNumber ?? string.Empty),
            Fold(name ?? string.Empty),
            Fold(email ?? string.Empty),
            Fold(phone ?? string.Empty),
        ];
        static bool Holds(string field, string word) => field.Contains(word, StringComparison.Ordinal);

        if (!Words.All(word => word == sent || fields.Any(field => Holds(field, word))))
            return null;

        if (Words.Any(word => word == fields[0]))
            return 0;

        for (var i = 0; i < fields.Length; i++)
        {
            if (Words.Any(word => Holds(fields[i], word)))
                return i + 1;
        }

        return fields.Length + 1;
    }

    /// <summary>
    /// What a row matched that it does not show: a word in neither its number nor its name, but in the phone (by its
    /// digits) or else the e-mail. ikas's search reads both, and a list that shows only the first two leaves "20"
    /// looking as if it matched nothing — on the live store, eight of nine such rows had it in the phone.
    /// </summary>
    public IkasSearchMatch? HiddenMatch(string orderNumber, string? name, string? phone, string? email)
    {
        var shown = Fold($"{orderNumber} {name}");
        var unseen = Words.Where(word => !shown.Contains(word, StringComparison.Ordinal)).ToList();
        if (unseen.Count == 0)
            return null;

        var digits = string.Concat((phone ?? string.Empty).Where(char.IsAsciiDigit));
        if (digits.Length > 0 && unseen.Any(word => word.All(char.IsAsciiDigit) && digits.Contains(word, StringComparison.Ordinal)))
            return IkasSearchMatch.Phone;

        var folded = Fold(email ?? string.Empty);
        return folded.Length > 0 && unseen.Any(word => folded.Contains(word, StringComparison.Ordinal))
            ? IkasSearchMatch.Email
            : null;
    }
}
