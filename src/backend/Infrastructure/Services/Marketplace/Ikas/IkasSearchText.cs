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
    /// <summary>
    /// The most words counted at ikas to find the rarest. Each is one more search inside the count call, so a pasted
    /// address must not become fifty of them; past this many, the words left over are still matched here.
    /// </summary>
    public const int MaxCountedWords = 4;

    private IkasSearchText(IReadOnlyList<string> words)
    {
        Words = words;
        // The longest, because a word of one or two letters is in nearly every order and never the rarest; in the order
        // typed, so the count call reads the way the search was written.
        var longest = words.OrderByDescending(word => word.Length).Take(MaxCountedWords).ToHashSet(StringComparer.Ordinal);
        CountedWords = [.. words.Where(longest.Contains)];
    }

    /// <summary>The distinct words, folded, in the order typed.</summary>
    public IReadOnlyList<string> Words { get; }

    /// <summary>The words ikas is asked to count, one of which it is then asked for: at most <see cref="MaxCountedWords"/>.</summary>
    public IReadOnlyList<string> CountedWords { get; }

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
        // Each field read once, for the match and the rank alike; the phone by its digits, however it was spaced.
        var number = Fold(orderNumber ?? string.Empty);
        var foldedName = Fold(name ?? string.Empty);
        var foldedEmail = Fold(email ?? string.Empty);
        var phoneDigits = Digits(phone);
        Func<string, bool>[] fields =
        [
            word => number.Contains(word, StringComparison.Ordinal),
            word => foldedName.Contains(word, StringComparison.Ordinal),
            word => foldedEmail.Contains(word, StringComparison.Ordinal),
            word => InPhone(phoneDigits, word),
        ];

        if (!Words.All(word => word == sent || fields.Any(holds => holds(word))))
            return null;

        if (Words.Any(word => word == number))
            return 0;

        for (var i = 0; i < fields.Length; i++)
        {
            if (Words.Any(fields[i]))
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

        var phoneDigits = Digits(phone);
        if (unseen.Any(word => InPhone(phoneDigits, word)))
            return IkasSearchMatch.Phone;

        var folded = Fold(email ?? string.Empty);
        return folded.Length > 0 && unseen.Any(word => folded.Contains(word, StringComparison.Ordinal))
            ? IkasSearchMatch.Email
            : null;
    }

    /// <summary>
    /// A word written as a phone number is — digits, perhaps with <c>+ ( ) - .</c> — found among the phone's digits. A
    /// phone is stored "+90 532 320 07 41" as often as "05323200741", and either must hold "3200741".
    /// </summary>
    private static bool InPhone(string phoneDigits, string word)
    {
        if (phoneDigits.Length == 0 || !word.All(c => char.IsAsciiDigit(c) || c is '+' or '(' or ')' or '-' or '.'))
            return false;

        var digits = Digits(word);
        return digits.Length > 0 && phoneDigits.Contains(digits, StringComparison.Ordinal);
    }

    private static string Digits(string? text) => string.Concat((text ?? string.Empty).Where(char.IsAsciiDigit));
}
