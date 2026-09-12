using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Tests.ExchangeRates;

/// <summary>
/// What a hand-typed has gram rate is allowed to be.
/// </summary>
/// <remarks>
/// <para>The field exists for the minutes the feed is down, and the figure it takes is the one thing
/// on a fiş nothing can correct afterwards: it seals the drawer's cost basis, decides every profit
/// column, and converts a residual into grams the customer owes. The server bounded it with
/// <c>&gt; 0</c> — so a seller typing <c>1</c> for <c>7.000</c> could post a sixty-thousand-gram debt
/// against a ₺60.000 fiş, and everything downstream added up.</para>
///
/// <para>The band is deliberately absurd rather than tight: a real rate can move, and the counter —
/// not this — is who decides whether a surprising figure is right. What is refused is only what no
/// rate could be.</para>
/// </remarks>
public class PureGoldRateBoundsTests
{
    private const decimal LastKnown = 7_000m;

    [Theory]
    [InlineData(7_000)] // the figure itself
    [InlineData(7_350)] // a day's move
    [InlineData(6_300)] // and the other way
    [InlineData(20_000)] // surprising, and a person's to judge
    [InlineData(2_000)]
    public void AFigureAPersonCouldDefend_Passes(decimal entered) =>
        Assert.True(PureGoldRateBounds.IsPlausible(entered, LastKnown));

    [Theory]
    [InlineData(1)] // the one that cost a cari sixty thousand grams
    [InlineData(700)] // a digit short
    [InlineData(70_000)] // a digit long
    public void ASlippedDigit_IsRefused(decimal entered) =>
        Assert.False(PureGoldRateBounds.IsPlausible(entered, LastKnown));

    /// <summary>
    /// Nothing on record means no opinion: refusing here would close the one door a typed rate is for.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData(0d)]
    [InlineData(-1d)]
    public void WithNoUsableLastKnownRate_AnythingPasses(double? lastKnown) =>
        Assert.True(PureGoldRateBounds.IsPlausible(1m, (decimal?)lastKnown));

    /// <summary>The band is symmetric, and the edges are inside it.</summary>
    [Fact]
    public void TheEdgesOfTheBandAreAllowed()
    {
        Assert.True(PureGoldRateBounds.IsPlausible(LastKnown * PureGoldRateBounds.MaxFactorFromLastKnown, LastKnown));
        Assert.True(PureGoldRateBounds.IsPlausible(LastKnown / PureGoldRateBounds.MaxFactorFromLastKnown, LastKnown));
    }
}
