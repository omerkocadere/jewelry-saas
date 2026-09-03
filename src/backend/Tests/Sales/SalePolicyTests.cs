using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// How far a seller may go on their own, and where the shop stops caring who is asking.
/// </summary>
/// <remarks>
/// The reference ring: costs 1,370 has, labelled 1,781 has — ₺9.590 and ₺12.467 at a ₺7.000 gram. The
/// reference purchase: 2,60 g of 14K hurda, standard ₺10.374, metal ₺10.647.
/// </remarks>
public class SalePolicyTests
{
    private const decimal Label = 12_467m;
    private const decimal Cost = 9_590m;
    private const decimal Standard = 10_374m;
    private const decimal MetalValue = 10_647m;

    // ── Selling ───────────────────────────────────────────────────────────────

    [Fact]
    public void AtZeroLatitude_TheLabelIsTheSellerLimit()
    {
        // The default, and the whole point of the setting: the shop's price is the price, and a seller
        // who wants to go under it asks.
        Assert.Equal(PriceVerdict.Allowed, SalePolicy.ForSale(Label, Label, Cost, 0m, isOwner: false));
        Assert.Equal(PriceVerdict.Refused, SalePolicy.ForSale(Label - 0.01m, Label, Cost, 0m, isOwner: false));
    }

    [Fact]
    public void WithLatitude_ASellerMayHaggleDownToTheFloorAndNoFurther()
    {
        // 12.467 less 10% is 11.220,30.
        Assert.Equal(11_220.30m, SalePolicy.FloorUnder(Label, 10m));
        Assert.Equal(PriceVerdict.Allowed, SalePolicy.ForSale(11_220.30m, Label, Cost, 10m, isOwner: false));
        Assert.Equal(PriceVerdict.Refused, SalePolicy.ForSale(11_220.29m, Label, Cost, 10m, isOwner: false));
    }

    [Fact]
    public void ASellerNeverReachesTheRedLine_BecauseTheLatitudeBindsFirst()
    {
        // A latitude wide enough to cross the cost still refuses at the cost, not at the floor — the
        // two lines are checked in the order that makes the tighter one win whichever it is.
        Assert.Equal(PriceVerdict.Refused, SalePolicy.ForSale(Cost - 1m, Label, Cost, 90m, isOwner: false));
    }

    [Fact]
    public void AnOwnerIsNotBoundByTheLatitude_ButIsAskedAboutTheCost()
    {
        // ₺10.000 is a fifth under the label — refused for staff at zero latitude — and still over the
        // ₺9.590 cost, so the owner is simply allowed. Deliberately not "half the label": that lands
        // under the cost and would be testing the red line while claiming to test the yellow one.
        Assert.Equal(PriceVerdict.Refused, SalePolicy.ForSale(10_000m, Label, Cost, 0m, isOwner: false));
        Assert.Equal(PriceVerdict.Allowed, SalePolicy.ForSale(10_000m, Label, Cost, 0m, isOwner: true));

        // A kuruş under the cost is a different question, and the answer is a question back.
        Assert.Equal(
            PriceVerdict.NeedsConfirmation,
            SalePolicy.ForSale(Cost - 0.01m, Label, Cost, 0m, isOwner: true)
        );
    }

    [Fact]
    public void SellingAboveTheLabel_IsNeverAnyonesProblem()
    {
        Assert.Equal(PriceVerdict.Allowed, SalePolicy.ForSale(Label * 2m, Label, Cost, 0m, isOwner: false));
    }

    [Fact]
    public void AnUnpricedLine_HasNoFloorToBeUnder()
    {
        // No label and no cost: a rate outage, or a piece nothing quotes. Refusing here would stop the
        // counter over a missing figure rather than over a bad price.
        Assert.Equal(PriceVerdict.Allowed, SalePolicy.ForSale(1m, label: null, cost: null, 0m, isOwner: false));
    }

    // ── Buying ────────────────────────────────────────────────────────────────

    [Fact]
    public void AtZeroLatitude_TheStandardIsTheSellerCeiling()
    {
        // This is the case that started it: a seller paying 1000 milyem for metal that holds 585.
        Assert.Equal(PriceVerdict.Allowed, SalePolicy.ForPurchase(Standard, Standard, MetalValue, 0m, isOwner: false));
        Assert.Equal(
            PriceVerdict.Refused,
            SalePolicy.ForPurchase(Standard + 0.01m, Standard, MetalValue, 0m, isOwner: false)
        );
    }

    [Fact]
    public void PayingOverTheMetalItself_IsRefusedForStaffAndQuestionedForAnOwner()
    {
        var overMelt = MetalValue + 1m;

        Assert.Equal(PriceVerdict.Refused, SalePolicy.ForPurchase(overMelt, Standard, MetalValue, 50m, isOwner: false));
        Assert.Equal(
            PriceVerdict.NeedsConfirmation,
            SalePolicy.ForPurchase(overMelt, Standard, MetalValue, 0m, isOwner: true)
        );
    }

    [Fact]
    public void ACoinHasNoMeltCeiling_BecauseItsWorthIsAQuoteNotAMelt()
    {
        // A çeyrek costs more than the gold in it — that is what a coin is. A melt ceiling here would
        // refuse every coin the shop buys.
        Assert.Equal(
            PriceVerdict.Allowed,
            SalePolicy.ForPurchase(50_000m, standard: 50_000m, metalValue: null, 0m, isOwner: false)
        );
    }

    // ── The two ends of the same number ───────────────────────────────────────

    [Fact]
    public void TheLatitudeWidensBothDirectionsEqually()
    {
        Assert.Equal(900m, SalePolicy.FloorUnder(1000m, 10m));
        Assert.Equal(1100m, SalePolicy.CeilingOver(1000m, 10m));
    }

    [Fact]
    public void TheLimitsRoundOutward_SoAPrintedLimitIsAnAcceptedOne()
    {
        // 333,33 exactly: the floor rounds down and the ceiling up, because a figure the POS shows as
        // the limit has to be one the server takes. Rounding to nearest leaves a kuruş that reads as
        // allowed and is refused.
        Assert.Equal(333.33m, SalePolicy.FloorUnder(1000m, 66.667m));
        Assert.Equal(1666.67m, SalePolicy.CeilingOver(1000m, 66.667m));
    }
}
