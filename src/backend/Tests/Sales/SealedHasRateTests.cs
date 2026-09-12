using KuyumSmart.Application.Sales.Common;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// The one rate that stands for a whole period, when every fiş sealed its own.
/// </summary>
/// <remarks>
/// <para><b>The Mal panel prints a has rate for each side and told the reader to compare it to the
/// market — against a rate that was nowhere on the screen.</b> This is that rate, and it cannot be
/// today's quote: asked for "Bu ay", today's quote judges August's trades at September's price.</para>
///
/// <para>So it is the shop's own. Every fiş carries the rate it was rung up at, and each is weighed by
/// the metal it actually moved. On a one-fiş day the answer is simply that fiş's rate, which is what
/// makes it readable beside the two per-side figures above it.</para>
/// </remarks>
public class SealedHasRateTests
{
    [Fact]
    public void OneFis_AnswersWithItsOwnSealedRate()
    {
        var rate = SealedHasRate.Average([new SealedRateGroup(7_000m, 10.547m)]);

        Assert.Equal(7_000m, rate);
    }

    [Fact]
    public void TheTradeThatMovedMoreMetal_WeighsMore()
    {
        // Nine has rung up at ₺7.000 and one at ₺8.000. Counted a fiş at a time the answer is ₺7.500 —
        // a price no gram on either fiş changed hands at.
        var rate = SealedHasRate.Average([new SealedRateGroup(7_000m, 9m), new SealedRateGroup(8_000m, 1m)]);

        Assert.Equal(7_100m, rate);
    }

    [Fact]
    public void AFisThatMovedNoMetal_DoesNotVote()
    {
        // An all-cash fiş: a service rung up, a cari tahsilat. It sealed a rate because every fiş does,
        // and that rate governed no metal, so it cannot pull the shop's average anywhere.
        var rate = SealedHasRate.Average([new SealedRateGroup(7_000m, 4m), new SealedRateGroup(9_999m, 0m)]);

        Assert.Equal(7_000m, rate);
    }

    [Fact]
    public void AFisSealedWithoutARate_IsLeftOutRatherThanCountedAsFree()
    {
        // The feed was silent and nobody typed one, so the document carries no rate at all. Folded in
        // as a nought it drags the shop's rate toward nothing and the screen quotes a price gold has
        // never had. The legacy rows holding 0m instead of null are the same case.
        Assert.Equal(7_000m, SealedHasRate.Average([new SealedRateGroup(7_000m, 4m), new SealedRateGroup(null, 4m)]));
        Assert.Equal(7_000m, SealedHasRate.Average([new SealedRateGroup(7_000m, 4m), new SealedRateGroup(0m, 4m)]));
    }

    [Fact]
    public void APeriodThatMovedNoMetal_IsNullRatherThanZero()
    {
        // A day of pure cash, or a silver-only counter. "₺0,00" reads as gold being free; absent reads
        // as what it is — nothing here to price.
        Assert.Null(SealedHasRate.Average([]));
        Assert.Null(SealedHasRate.Average([new SealedRateGroup(7_000m, 0m)]));
    }
}
