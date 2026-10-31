using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// A letter necklace is found by its letters in any order: what is written on a piece keeps its letter charms, folded and
/// sorted, and a term is read the same way. Staff remember the letters, not the order they were typed in.
/// </summary>
public class PieceLettersTests
{
    /// <summary>The ways customers wrote their letters on KuyumSmartTest: the letters are kept, every word and number left.</summary>
    [Theory]
    [InlineData("İ+R+E+M+SONSUZ+BOŞ KALP", "eimr")]
    [InlineData("Y büyük E S küçük", "esy")]
    [InlineData("M büyük B-A küçük", "abm")]
    [InlineData("E büyük,h m kucuk", "ehm")]
    [InlineData("T ve K harfi 9 nazar boncuğu 10 küçük kalp", "kt")]
    [InlineData("O y e", "eoy")]
    [InlineData("PINAR M 3. Figür( 2 adet)4. Figür 8. Figür 21Figür 24/21 figür", "m")]
    public void ThePiecesLetters_AreItsOneLetterParts_FoldedAndSorted(string written, string key) =>
        Assert.Equal(key, OrderSearchText.LetterKeyOf(written));

    /// <summary>A letter written twice is two charms: both are kept, so "aab" is not "ab".</summary>
    [Theory]
    [InlineData("A+A+B", "aab")]
    [InlineData("B A A", "aab")]
    [InlineData("Z Z (HER İKİSİDE Z HARFİ)", "zzz")]
    public void ARepeatedLetter_IsKeptEachTime(string written, string key) =>
        Assert.Equal(key, OrderSearchText.LetterKeyOf(written));

    /// <summary>Turkish letters fold as the search box folds them: İ, I, ı and i are one letter, Ş is s.</summary>
    [Theory]
    [InlineData("İ I ı i", "iiii")]
    [InlineData("Ş Ç Ğ Ü Ö", "cgosu")]
    [InlineData("ş+ç+ğ+ü+ö", "cgosu")]
    [InlineData("İ", "i")]
    public void TurkishLetters_FoldAsTheSearchFolds(string written, string key) =>
        Assert.Equal(key, OrderSearchText.LetterKeyOf(written));

    /// <summary>Words, numbers and a letter glued to a digit are not charms.</summary>
    [Theory]
    [InlineData("SONSUZ BOŞ KALP")]
    [InlineData("büyük küçük ve harfi nazar")]
    [InlineData("9 10 21")]
    [InlineData("M3 8taç A1")]
    [InlineData("Ezel & Efe & Berk")]
    public void WordsAndNumbers_AreNotLetters(string written) => Assert.Equal("", OrderSearchText.LetterKeyOf(written));

    /// <summary>
    /// Spaces, commas, plus and minus signs, slashes and full stops part the letters, and so does any space, tab or line
    /// break. Nothing else does: "O&amp;İ" is one part of two letters, so no charm.
    /// </summary>
    [Theory]
    [InlineData("a b", "ab")]
    [InlineData("a,b", "ab")]
    [InlineData("a+b", "ab")]
    [InlineData("a-b", "ab")]
    [InlineData("a/b", "ab")]
    [InlineData("M.E.M.Ç", "cemm")]
    [InlineData("a\tb\nc d", "abcd")]
    [InlineData("  , a ,, + b  ", "ab")]
    [InlineData("O&İ", "")]
    [InlineData("ab", "")]
    public void TheSeparators_PartTheLetters(string written, string key) =>
        Assert.Equal(key, OrderSearchText.LetterKeyOf(written));

    /// <summary>
    /// A letter is read through what is around it: quotes, brackets and an emoji drop out with the fold, so "S" in quotes
    /// and (H) are charms, as customers wrote them on KuyumSmartTest.
    /// </summary>
    [Theory]
    [InlineData("\"S\"", "s")]
    [InlineData("(H) harfi içine (İbrahim )", "h")]
    [InlineData("Ö ‘E", "eo")]
    [InlineData("Diyar D)", "d")]
    [InlineData("A🧿 B", "ab")]
    [InlineData("🧿 💕", "")]
    public void ALetterAmongMarks_IsStillALetter(string written, string key) =>
        Assert.Equal(key, OrderSearchText.LetterKeyOf(written));

    /// <summary>
    /// Nothing beyond the Basic Multilingual Plane is a letter: a compatibility ideograph there folds into one of the plane's,
    /// and SQL Server reads it as two halves, so the backfill could not read it as the app does.
    /// </summary>
    [Fact]
    public void ALetterBeyondThePlane_IsNoCharm()
    {
        Assert.Equal("丽", OrderSearchText.Compact("\U0002F800"));

        Assert.Equal("", OrderSearchText.LetterKeyOf("\U0002F800"));
        Assert.Equal("a", OrderSearchText.LetterKeyOf("A \U0002F800"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NothingWritten_IsNoLetters(string? written) => Assert.Equal("", OrderSearchText.LetterKeyOf(written));

    /// <summary>The longest writing a piece holds is at most half letters: the key's column fits every one.</summary>
    [Fact]
    public void TheMostLettersAPieceHolds_FitTheKey()
    {
        var written = string.Join(' ', Enumerable.Repeat("a", TrackedOrderLine.LetterKeyMaxLength));
        Assert.True(written.Length <= TrackedOrderLine.PersonalizationMaxLength);

        Assert.Equal(TrackedOrderLine.LetterKeyMaxLength, OrderSearchText.LetterKeyOf(written).Length);
    }

    /// <summary>A term's letters are taken in any order: every letter it holds, folded and sorted; the rest is ignored.</summary>
    [Theory]
    [InlineData("mire", "eimr")]
    [InlineData("eimr", "eimr")]
    [InlineData("E-İ M R", "eimr")]
    [InlineData("RİME", "eimr")]
    [InlineData("ŞAh", "ahs")]
    [InlineData("a1b2", "ab")]
    [InlineData("baa", "aab")]
    [InlineData(" 12 ", "")]
    [InlineData(null, "")]
    public void ATermsLetters_AreTakenInAnyOrder(string? term, string letters) =>
        Assert.Equal(letters, OrderSearchText.LettersOf(term));

    /// <summary>The key is the piece's own: written whenever what is on it is, on entry and on every edit.</summary>
    [Fact]
    public void APiece_KeepsItsLetters_ThroughAnEdit()
    {
        var now = new DateTimeOffset(2026, 10, 31, 9, 0, 0, TimeSpan.Zero);
        var customer = new OrderCustomer("Emel Acemi", "05321112233", "İstanbul", "Avcılar", "Merkez mah.");
        var terms = new OrderTerms(null, false, null, null);
        var order = TrackedOrder
            .Enter(1, now, customer, terms, null, 0m, null, [Necklace("İ+R+E+M+SONSUZ")], 1, now)
            .Value;
        var piece = Assert.Single(order.Lines);
        Assert.Equal("eimr", piece.LetterKey);

        var edited = order.Edit(
            customer,
            terms,
            null,
            0m,
            null,
            [Necklace("A B")],
            [piece.Id],
            now,
            null,
            null,
            null,
            markUpdated: false
        );

        Assert.True(edited.IsSuccess);
        Assert.Equal("ab", Assert.Single(order.Lines).LetterKey);
    }

    private static OrderLineDraft Necklace(string written) =>
        new(null, null, "Aile Kolyesi", null, 1, 1000m, new LineAttributes(written));
}
