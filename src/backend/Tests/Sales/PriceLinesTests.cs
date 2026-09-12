using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// Which of a line's two figures is the shop's price list and which is the point it starts losing.
/// </summary>
/// <remarks>
/// <see cref="SalePolicy"/> is right about what to do with the two lines; this is about handing it
/// the right ones. Both bugs these pin were on the item side of the fiş: a drawer line arrived with
/// the shop's standard in the cost slot, and a product's label was rebuilt out of a rounded fine-gram
/// column instead of the money the price was quoted in.
/// </remarks>
public class PriceLinesTests
{
    // The reference ring: 3,37 g of 22K, 0,1234 milyem of labour, 18% target margin, has at ₺7.000.
    private const decimal NetWeight = 3.37m;
    private const decimal Workmanship = 0.1234m;
    private const decimal Margin = 18m;
    private const decimal HasRate = 7_000m;

    private static decimal MoneyCost =>
        ProductCost.MoneyOf(PricingMode.GramBased, Karat.Karat22, NetWeight, Workmanship, null, HasRate)!.Value;

    /// <summary>What the product screen prints for the same piece — cost plus margin, to the kuruş.</summary>
    private static decimal ScreenPrice => Math.Round(MoneyCost * (1 + Margin / 100m), 2);

    [Fact]
    public void AProductIsLabelledAtItsCostPlusTheMargin_AndLosesBelowTheCost()
    {
        var lines = PriceLines.ForProduct(10_000m, 30m);

        Assert.Equal(13_000m, lines.Label);
        Assert.Equal(10_000m, lines.Red);
    }

    [Fact]
    public void AnUncostedProductHasNeitherLine()
    {
        // A silver piece or a fixed-cost one while the feed is down. Inventing a label from a missing
        // rate would refuse a sale over an outage.
        Assert.Equal(PriceLines.None, PriceLines.ForProduct(null, 30m));
    }

    [Fact]
    public void ThePriceOnTheScreenIsAlwaysAtOrAboveTheFloorItIsMeasuredAgainst()
    {
        // The regression: the label used to be rebuilt as `round3(round3(has cost) × (1 + margin)) ×
        // rate`, which for this ring lands ₺5 above the ₺28.932,95 the POS prints — and at the default
        // latitude of zero the floor IS the label, so the seller was refused the figure on the screen.
        var floor = SalePolicy.FloorUnder(PriceLines.ForProduct(MoneyCost, Margin).Label!.Value, 0m);

        Assert.True(ScreenPrice >= floor, $"screen {ScreenPrice} < floor {floor}");
        Assert.Equal(
            PriceVerdict.Allowed,
            SalePolicy.ForSale(ScreenPrice, PriceLines.ForProduct(MoneyCost, Margin).Label, MoneyCost, 0m, isOwner: false)
                .Verdict
        );
    }

    [Fact]
    public void ADrawerLinesStandardIsItsLabel_NotItsCost()
    {
        // A çeyrek the shop would ask ₺10.800 for. The standard is a price list, so the latitude
        // widens it: with 10% a seller may let it go at ₺9.720, and at zero latitude the refusal
        // quotes the standard back rather than falling silent the way a cost does.
        var lines = PriceLines.ForValuable(ValuableKind.GoldCoin, standard: 10_800m, metalValue: 9_500m);

        Assert.Equal(10_800m, lines.Label);

        Assert.Equal(PriceVerdict.Allowed, SalePolicy.ForSale(9_720m, lines.Label, lines.Red, 10m, isOwner: false).Verdict);

        var refused = SalePolicy.ForSale(10_799m, lines.Label, lines.Red, 0m, isOwner: false);
        Assert.Equal(PriceVerdict.Refused, refused.Verdict);
        Assert.Equal(10_800m, refused.Limit);
    }

    [Fact]
    public void AnOwnerSellingUnderTheStandard_IsNotAskedToConfirmALossThatIsNotOne()
    {
        // The standard already carries the shop's margin. Asked as a cost, every haggled drawer sale
        // raised a "below cost, confirm" dialog over a line that was still ahead of the metal.
        var lines = PriceLines.ForValuable(ValuableKind.GoldCoin, standard: 10_800m, metalValue: 9_500m);

        Assert.Equal(PriceVerdict.Allowed, SalePolicy.ForSale(10_000m, lines.Label, lines.Red, 0m, isOwner: true).Verdict);
    }

    [Fact]
    public void ScrapAndBullionCarryAMeltLine_AndNothingElseDoes()
    {
        Assert.Equal(9_500m, PriceLines.ForValuable(ValuableKind.ScrapGold, 10_374m, 9_500m).Red);
        Assert.Equal(9_500m, PriceLines.ForValuable(ValuableKind.GoldBar, 10_374m, 9_500m).Red);

        // A coin is worth its quote and a banknote its face — on both sides of the counter. Treating
        // melt as a limit would refuse a çeyrek sold at the going rate and every one the shop buys.
        Assert.Null(PriceLines.ForValuable(ValuableKind.GoldCoin, 10_800m, 9_500m).Red);
        Assert.Null(PriceLines.ForValuable(ValuableKind.Cash, 34_000m, 0m).Red);
        Assert.Null(PriceLines.ForValuable(ValuableKind.ScrapSilver, 900m, 0m).Red);
    }
}
