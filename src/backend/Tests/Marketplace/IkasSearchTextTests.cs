using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

namespace KuyumSmart.Tests.Marketplace;

/// <summary>
/// The search box, as ikas can answer it. Measured against the live store on 2026-10-01: ikas matches a folded,
/// lower-case text ("basak" finds "Başak", "kunal" finds "Kunalı") but does not fold what it is sent — "Başak"
/// found nothing — and two words never match at all.
/// </summary>
public class IkasSearchTextTests
{
    [Theory]
    [InlineData("Başak", "basak")]
    [InlineData("KUNALI", "kunali")]
    [InlineData("Çiğdem", "cigdem")]
    [InlineData("Ahıska", "ahiska")]
    [InlineData("İrem Öztürk", "irem ozturk")]
    [InlineData("Hâle", "hale")]
    public void Folding_LeavesWhatIkasMatches(string typed, string folded) =>
        Assert.Equal(folded, typed.FoldDiacritics());

    [Fact]
    public void AnOrderNumber_LosesItsHash() => Assert.Equal(["3943"], IkasSearchText.Parse("#3943")!.Words);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" # ")]
    public void NothingTyped_IsNoSearch(string? typed) => Assert.Null(IkasSearchText.Parse(typed));

    [Fact]
    public void OneWord_IsIkassAlone()
    {
        var text = IkasSearchText.Parse("  Başak ")!;

        Assert.Equal(["basak"], text.Words);
        Assert.False(text.NeedsLocalMatch);
    }

    /// <summary>Several words are kept in the order typed; which one ikas is asked for is the client's count to decide.</summary>
    [Fact]
    public void TwoWords_AreKept_InTheOrderTyped()
    {
        var text = IkasSearchText.Parse("Başak  Kunalı")!;

        Assert.True(text.NeedsLocalMatch);
        Assert.Equal(["basak", "kunali"], text.Words);
    }

    [Fact]
    public void ARepeatedWord_IsOneWord() => Assert.False(IkasSearchText.Parse("basak Başak")!.NeedsLocalMatch);

    /// <summary>
    /// Each counted word is one more search at ikas, so a pasted address does not become fifty: the longest few are
    /// counted — a one-letter word is in nearly every order and never the rarest — and kept in the order typed.
    /// </summary>
    [Fact]
    public void ManyWords_CountOnlyTheLongestFew()
    {
        var text = IkasSearchText.Parse("a ayse b yilmaz c kadikoy d 3200741")!;

        Assert.Equal(["ayse", "yilmaz", "kadikoy", "3200741"], text.CountedWords);
        Assert.Equal(8, text.Words.Count);
    }

    [Fact]
    public void AFewWords_AreAllCounted() =>
        Assert.Equal(["basak", "kunali"], IkasSearchText.Parse("Başak Kunalı")!.CountedWords);

    [Fact]
    public void TheRest_IsMatchedAgainstTheNumberAndTheNames()
    {
        var text = IkasSearchText.Parse("başak 3943")!;

        Assert.NotNull(text.Rank("3943", "3943", "Başak Kunalı", null, null));
        Assert.NotNull(text.Rank("3943", "3943", "Başak Kuyumculuk", null, null));
        Assert.Null(text.Rank("basak", "3944", "Başak Kunalı", null, null));
    }

    /// <summary>ikas found the sent word somewhere — an e-mail, a phone — so only the other words are checked here.</summary>
    [Fact]
    public void TheSentWord_IsNotCheckedAgain() =>
        Assert.NotNull(IkasSearchText.Parse("ayse gmail.com")!.Rank("gmail.com", "3926", "Ayşe Yılmaz", null, null));

    /// <summary>
    /// How plainly an order shows what was typed, lowest first: its own number, then a number it is part of, the
    /// customer's name, the e-mail, the phone — and last, a match ikas made somewhere this side does not read.
    /// </summary>
    /// <summary>
    /// The phone is read by its digits, as <see cref="IkasSearchText.HiddenMatch"/> reads it: ikas found "ayse", and the
    /// typed number is in a phone stored with spaces — the order holds both words and stays.
    /// </summary>
    [Theory]
    [InlineData("+90 532 320 07 41")]
    [InlineData("0532-320-0741")]
    public void ANumberInAPhoneWrittenWithSpaces_StillMatches(string phone) =>
        Assert.NotNull(IkasSearchText.Parse("ayse 3200741")!.Rank("ayse", "3943", "Ayşe Yılmaz", null, phone));

    /// <summary>A number typed the way a phone is written — a plus, a bracket, a dash — is its digits.</summary>
    [Fact]
    public void ANumberTypedAsAPhone_IsReadByItsDigits() =>
        Assert.NotNull(
            IkasSearchText.Parse("ayse +90532")!.Rank("ayse", "3943", "Ayşe Yılmaz", null, "+90 (532) 320 07 41")
        );

    /// <summary>A word with a letter in it is never a phone's, however many digits it holds.</summary>
    [Fact]
    public void AWordWithLetters_IsNeverInThePhone() =>
        Assert.Null(IkasSearchText.Parse("ayse a3200")!.Rank("ayse", "3943", "Ayşe Yılmaz", null, "05323200741"));

    [Theory]
    [InlineData("#3943", 0)]
    [InlineData("394", 1)]
    [InlineData("basak", 2)]
    [InlineData("yahoo", 3)]
    [InlineData("3200", 4)]
    [InlineData("zzz", 5)]
    public void Rank_FollowsWhereTheWordIsFound(string typed, int rank)
    {
        var text = IkasSearchText.Parse(typed)!;

        Assert.Equal(rank, text.Rank(text.Words[0], "3943", "Başak Kunalı", "customer1@yahoo.com", "05323200741"));
    }

    // ─── what a row cannot show ───────────────────────────────────────────────

    private static IkasSearchMatch? HiddenMatch(
        string typed,
        string number = "3943",
        string? phone = "05323200741",
        string? email = "customer1@yahoo.com"
    ) => IkasSearchText.Parse(typed)!.HiddenMatch(number, "Başak Kunalı", phone, email);

    /// <summary>ikas found "20" in the phone of an order whose number and name hold none — the row says so.</summary>
    [Fact]
    public void DigitsTheRowDoesNotShow_AreInThePhone() => Assert.Equal(IkasSearchMatch.Phone, HiddenMatch("20"));

    [Fact]
    public void APhoneWrittenWithSpaces_IsReadByItsDigits() =>
        Assert.Equal(IkasSearchMatch.Phone, HiddenMatch("3200", phone: "0532 320 07 41"));

    [Fact]
    public void ANumberTypedAsAPhone_PointsAtThePhone() =>
        Assert.Equal(IkasSearchMatch.Phone, HiddenMatch("+90532", phone: "+90 532 320 07 41"));

    [Fact]
    public void TextTheRowDoesNotShow_IsInTheEmail() => Assert.Equal(IkasSearchMatch.Email, HiddenMatch("yahoo"));

    [Theory]
    [InlineData("#3943")]
    [InlineData("başak")]
    public void WhatTheRowShows_PointsAtNothing(string typed) => Assert.Null(HiddenMatch(typed));

    [Fact]
    public void ANumberTheRowsOwnNumberHolds_PointsAtNothing() => Assert.Null(HiddenMatch("20", number: "3920"));

    /// <summary>A name and a number: the name is on the row, the number is in the phone.</summary>
    [Fact]
    public void TheWordTheRowDoesNotShow_IsTheOnePointedAt() =>
        Assert.Equal(IkasSearchMatch.Phone, HiddenMatch("Başak 3200"));

    [Fact]
    public void AMatchInNothingThisSideReads_PointsAtNothing() =>
        Assert.Null(HiddenMatch("20", phone: null, email: null));
}
