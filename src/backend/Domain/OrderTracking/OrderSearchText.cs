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
/// <para><b>A second reading, by the letters alone</b> (<see cref="LetterKeyOf"/>, <see cref="LettersOf"/>): a letter
/// necklace's charms in any order. Staff remember the letters, not the order the customer typed them in: "mire" finds
/// "İ+R+E+M+SONSUZ".</para>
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

    /// <summary>
    /// The letter charms written on a piece, folded and sorted: "İ+R+E+M+SONSUZ+BOŞ KALP" → "eimr", "A+A+B" → "aab",
    /// "Y büyük E S küçük" → "esy". Empty when it holds none.
    /// </summary>
    /// <remarks>
    /// <para>What is written is composed (NFC) and cut at every <see cref="SeparatesLetters">separator</see>: every
    /// character but a letter, a digit, a combining mark and an apostrophe. Each part whose fold (<see cref="Compact"/>)
    /// is exactly one letter is a charm. So a word (SONSUZ, büyük, ve, B'Sİ), a number and a letter glued to a digit ("M3")
    /// are none. Quotes and brackets are separators, so the letter in "S" or (H) is a part of its own, and "M(8)Y" or
    /// "O&amp;İ" hold two; an apostrophe stays in the part, so 'S' is one only because the fold drops it. A letter written
    /// twice is two charms. Writing that arrives decomposed reads as composed: a mark parts nothing.</para>
    /// <para>Nothing beyond the Basic Multilingual Plane counts, as letter or as anything else: it parts the letters
    /// around it, read before the composition, which would make a compatibility ideograph one of the plane's. SQL Server
    /// reads such a character as two halves, so the migration that wrote the keys of the pieces already taken
    /// (<c>PieceLetterKeys</c>) reads it the same way.</para>
    /// <para>Sorted ordinally, one character at a time, so the key's column compares it exactly
    /// (<c>Latin1_General_100_BIN2</c>) and a term's letters in order are a pattern of it (<see cref="LettersOf"/>).</para>
    /// </remarks>
    public static string LetterKeyOf(string? written)
    {
        if (string.IsNullOrWhiteSpace(written))
            return string.Empty;

        var text = string.Concat(written.Select(c => char.IsSurrogate(c) ? ' ' : c)).Normalize(NormalizationForm.FormC);
        var letters = new List<char>();
        var start = 0;
        for (var end = 0; end <= text.Length; end++)
        {
            if (end < text.Length && !SeparatesLetters(text[end]))
                continue;
            var folded = Compact(text[start..end]);
            if (folded.Length == 1 && char.IsLetter(folded[0]))
                letters.Add(folded[0]);
            start = end + 1;
        }

        letters.Sort();
        return new string([.. letters]);
    }

    /// <summary>
    /// A term's letters in any order: every letter it holds, folded and sorted — "mire", "R İ M E" and "e-i-m-r" are all
    /// "eimr". Digits and everything else are left out.
    /// </summary>
    /// <remarks>
    /// A piece holds the term's letters when its key (<see cref="LetterKeyOf"/>) holds each of them as often: some of the
    /// piece's may be missing from the term. Both sorted, that is the term's letters appearing in the key in order, with
    /// anything between them.
    /// </remarks>
    public static string LettersOf(string? term)
    {
        var letters = Compact(WithinThePlane(term)).Where(char.IsLetter).ToArray();
        Array.Sort(letters);
        return new string(letters);
    }

    /// <summary>
    /// What parts the letters written on a piece: every character but a letter, a digit, a combining mark and an
    /// apostrophe — a space of any kind, punctuation, brackets, symbols, emoji and the halves of anything beyond the Basic
    /// Multilingual Plane.
    /// </summary>
    /// <remarks>
    /// A mark parts nothing, or a decomposed word ("küçük" written k, u, ¨, c, ¸ …) would fall apart into one-letter
    /// charms. An apostrophe, straight (') or curly (’), joins a Turkish suffix to the letter it names ("B'Sİ", "E'nin"):
    /// parting there would make the letter a charm.
    /// </remarks>
    public static bool SeparatesLetters(char c) =>
        !char.IsLetterOrDigit(c)
        && CharUnicodeInfo.GetUnicodeCategory(c)
            is not (
                UnicodeCategory.NonSpacingMark
                or UnicodeCategory.SpacingCombiningMark
                or UnicodeCategory.EnclosingMark
            )
        && c is not ('\'' or '\u2019');

    /// <summary>A term without the halves of anything beyond the Basic Multilingual Plane, where a key holds no letter.</summary>
    private static string WithinThePlane(string? value) =>
        value?.Any(char.IsSurrogate) == true
            ? string.Concat(value.Where(c => !char.IsSurrogate(c)))
            : value ?? string.Empty;

    /// <summary>The fields, each compacted, joined by <see cref="Separator"/>; empty fields left out.</summary>
    public static string KeyOf(IEnumerable<string?> fields) =>
        string.Join(Separator, fields.Select(Compact).Where(field => field.Length > 0));
}
