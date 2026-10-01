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
    public void Folding_LeavesWhatIkasMatches(string typed, string folded) => Assert.Equal(folded, IkasSearchText.Fold(typed));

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

    [Fact]
    public void TheRest_IsMatchedAgainstTheNumberAndTheNames()
    {
        var text = IkasSearchText.Parse("başak 3943")!;

        Assert.True(text.Matches("3943", "3943", "Başak Kunalı", "Başak", "Kunalı", null));
        Assert.True(text.Matches("3943", "3943", null, null, null, "Başak Kuyumculuk"));
        Assert.False(text.Matches("basak", "3944", "Başak Kunalı", "Başak", "Kunalı", null));
    }

    /// <summary>ikas found the sent word somewhere — an e-mail, a phone — so only the other words are checked here.</summary>
    [Fact]
    public void TheSentWord_IsNotCheckedAgain() =>
        Assert.True(IkasSearchText.Parse("ayse gmail.com")!.Matches("gmail.com", "3926", "Ayşe Yılmaz", "Ayşe", "Yılmaz", null));

    /// <summary>
    /// How plainly an order shows what was typed, lowest first: its own number, then a number it is part of, the
    /// customer's name, the e-mail, the phone — and last, a match ikas made somewhere this side does not read.
    /// </summary>
    [Theory]
    [InlineData("#3943", 0)]
    [InlineData("394", 1)]
    [InlineData("basak", 2)]
    [InlineData("yahoo", 3)]
    [InlineData("3200", 4)]
    [InlineData("zzz", 5)]
    public void Rank_FollowsWhereTheWordIsFound(string typed, int rank) =>
        Assert.Equal(rank, IkasSearchText.Parse(typed)!.Rank("3943", "Başak Kunalı", "customer1@yahoo.com", "05323200741"));
}
