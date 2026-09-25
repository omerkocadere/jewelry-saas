using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// Pins the one place a sale line's three money figures are resolved.
/// </summary>
/// <remarks>
/// The counter says one of them out loud and the other two are arithmetic. Which one was said is the
/// whole content of this type: a lot price flattened into a unit price and multiplied back loses a
/// kuruş, and the kuruş does not stay lost — the basket hands it to whichever line is filled next.
/// </remarks>
public class LinePricingTests
{
    [Fact]
    public void APricePerGram_MultipliesOutToTheLine()
    {
        // "Gramını 3.850'den" — the ordinary way, and the one that never lost anything.
        var pricing = LinePricing.Of(PriceBasis.PerUnit, quantity: 2.60m, price: 3_850m);

        Assert.Equal(3_850m, pricing.UnitPrice);
        Assert.Equal(10_010m, pricing.Amount);
    }

    [Fact]
    public void APriceForTheWholeLot_ReachesTheLineExactly()
    {
        // "Bu 2,60 grama 10.000 veriyorum." The figure both sides agreed is the figure the fiş shows.
        var pricing = LinePricing.Of(PriceBasis.Lot, quantity: 2.60m, price: 10_000m);

        Assert.Equal(10_000m, pricing.Amount);
        Assert.Equal(3_846.1538m, pricing.UnitPrice);
    }

    [Fact]
    public void TheUnitPriceOfALot_IsAnExplanationAndNeedNotMultiplyBack()
    {
        // "Bu 10.301 liraya 250 dolar." $250 ÷ 10.301 is 0,024269…, and four decimals cannot hold it.
        // Printing the rounded kur beside the agreed total is what every counter receipt does;
        // recomputing the total from it — which is what this type exists to stop — would put $250,31 on
        // the fiş and move the cent onto whichever line the seller filled next.
        var pricing = LinePricing.Of(PriceBasis.Lot, quantity: 10_301m, price: 250m);

        Assert.Equal(250m, pricing.Amount);
        Assert.Equal(0.0243m, pricing.UnitPrice);
        Assert.Equal(250.31m, decimal.Round(pricing.UnitPrice * pricing.Quantity, 2));
    }

    [Fact]
    public void ALotSmallerThanOneUnit_StillKeepsTheTypedTotal()
    {
        // The case that rules out policing a client-sent total against a client-sent rate: under one
        // gram the rounding runs the other way — 384,62 over 0,10 g is 3.846,20, not the 3.846,1538 the
        // rate alone suggests — so an honest line would have been rejected by that cross-check.
        var pricing = LinePricing.Of(PriceBasis.Lot, quantity: 0.10m, price: 384.62m);

        Assert.Equal(384.62m, pricing.Amount);
        Assert.Equal(3_846.20m, pricing.UnitPrice);
    }

    [Fact]
    public void ASinglePiece_IsItsOwnTotal()
    {
        var pricing = LinePricing.ForOnePiece(12_467m);

        Assert.Equal(1m, pricing.Quantity);
        Assert.Equal(12_467m, pricing.UnitPrice);
        Assert.Equal(12_467m, pricing.Amount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AQuantityThatIsNotThere_IsRefused(int quantity)
    {
        // Under Lot it would divide by zero; under PerUnit it would book a line for nothing. Refused
        // once here rather than separately in each factory that used to check it.
        Assert.Throws<ArgumentOutOfRangeException>(
            () => LinePricing.Of(PriceBasis.PerUnit, quantity, 100m)
        );
    }

    [Fact]
    public void HalfAKurus_RoundsAwayFromZero_LikeEveryOtherFigureInTheLedger()
    {
        var pricing = LinePricing.Of(PriceBasis.PerUnit, quantity: 3m, price: 0.125m);

        // A unit price holds four decimals, so 0,125 stands; the line's 0,375 is the half kuruş.
        Assert.Equal(0.125m, pricing.UnitPrice);
        Assert.Equal(0.38m, pricing.Amount);
    }

    [Fact]
    public void AKur_KeepsFourDecimals()
    {
        // A lira priced in dollars. Two decimals made it 0,02, and 10.000 ₺ went on a dollar fiş as $200.
        var pricing = LinePricing.Of(PriceBasis.PerUnit, quantity: 10_000m, price: 0.024301m);

        Assert.Equal(0.0243m, pricing.UnitPrice);
        Assert.Equal(243m, pricing.Amount);
    }
}
