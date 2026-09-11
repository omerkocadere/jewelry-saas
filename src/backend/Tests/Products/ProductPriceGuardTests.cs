using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Tests.Products;

/// <summary>
/// The shop's price rules for a barcoded piece, which until now only one of the two selling doors
/// asked.
/// </summary>
/// <remarks>
/// <para><b>The hole this closes.</b> <c>MarkAsSoldCommand</c> — the quick sale on the product screen
/// — wrote <c>Product.MarkSold</c> straight from the price in the box, with no cost check, no seller
/// floor and no question, behind <c>AnyTenantRolePolicy</c>. A seller refused a lira under their floor
/// at the till could sell the same ₺12.306 bracelet for ₺1 from the product screen. A control one
/// screen enforces and another does not is not a control, so both doors now ask
/// <see cref="ProductPriceGuard"/>.</para>
///
/// <para>The reference ring is <c>ProductCostTests</c>' own: 14 ayar, 2,00 gr, 100 milyem işçilik, 30%
/// margin. <c>(0,100 + 0,585) × 2,00 = 1,370</c> has, which at a ₺7.000 gram is <b>₺9.590</b> of cost
/// and <b>₺12.467</b> of label.</para>
/// </remarks>
public class ProductPriceGuardTests
{
    private const decimal HasRate = 7_000m;
    private const decimal Cost = 9_590m;
    private const decimal Label = 12_467m;

    private static Product Ring(decimal profitMargin = 30.00m, MetalType metal = MetalType.Gold) =>
        new()
        {
            PricingMode = PricingMode.GramBased,
            MetalType = metal,
            Purity = Karat.Karat14,
            GrossWeight = 2.00m,
            NetWeight = 2.00m,
            Workmanship = 0.100m,
            ProfitMargin = profitMargin,
        };

    /// <summary>The judgement both doors make, spelled once so a test cannot drift from the handler.</summary>
    private static PriceRuling Judge(decimal agreed, decimal latitude, bool isOwner)
    {
        var lines = ProductPriceGuard.LinesFor(Ring(), HasRate, costCtx: null);

        return SalePolicy.ForSale(agreed, lines.Label, lines.Red, latitude, isOwner);
    }

    [Fact]
    public void ThePieceIsCostedFromItsOwnMilyem_AndLabelledAtCostPlusMargin()
    {
        var lines = ProductPriceGuard.LinesFor(Ring(), HasRate, costCtx: null);

        Assert.Equal(Cost, lines.Red);
        Assert.Equal(Label, lines.Label);
    }

    [Fact]
    public void ALiraSaleOfATwelveThousandLiraPiece_IsRefusedForStaff()
    {
        // The screenshot that started this: BLZ-00006, ₺12.306 on the label, sold for ₺1 with no
        // warning of any kind. At zero latitude the label is the floor, so this is refused outright.
        var ruling = Judge(agreed: 1m, latitude: 0m, isOwner: false);

        Assert.Equal(PriceVerdict.Refused, ruling.Verdict);
    }

    [Fact]
    public void UnderTheCost_StaffAreRefusedWithoutBeingToldTheCost()
    {
        // A latitude wide enough that the floor falls below the cost: the cost is what binds, and the
        // cost is the one number a seller must never be handed. Same rule as the till.
        var ruling = Judge(agreed: Cost - 1m, latitude: 90m, isOwner: false);

        Assert.Equal(PriceVerdict.Refused, ruling.Verdict);
        Assert.Null(ruling.Limit);
        Assert.Null(ruling.Crossed);
    }

    [Fact]
    public void UnderTheCost_AnOwnerIsAskedAndToldByHowMuch()
    {
        var ruling = Judge(agreed: 1m, latitude: 0m, isOwner: true);

        Assert.Equal(PriceVerdict.NeedsConfirmation, ruling.Verdict);
        // ₺9.589 of loss on a one-lira sale, which is what the dialog puts on screen.
        Assert.Equal(Cost, ruling.Crossed);
    }

    [Fact]
    public void BetweenTheCostAndTheLabel_AnOwnerIsSimplyAllowed()
    {
        // Giving up margin is an owner's call and asks nobody anything. Deliberately not a figure
        // under the cost, which would test the red line while claiming to test the yellow one.
        Assert.Equal(PriceVerdict.Allowed, Judge(agreed: 10_000m, latitude: 0m, isOwner: true).Verdict);
    }

    [Fact]
    public void AtTheLabel_EverybodyIsAllowed()
    {
        Assert.Equal(PriceVerdict.Allowed, Judge(Label, latitude: 0m, isOwner: false).Verdict);
    }

    [Fact]
    public void APieceNothingCanPrice_HasNoLineToBeUnder()
    {
        // A silver piece or a fixed-cost one with no rate board: `LinesFor` answers null on both
        // lines, and `SalePolicy` allows. Refusing here would close the counter over a feed outage
        // rather than over a bad price — the same trade the till makes.
        var lines = ProductPriceGuard.LinesFor(Ring(metal: MetalType.Silver), HasRate, costCtx: null);

        Assert.Null(lines.Red);
        Assert.Null(lines.Label);
        Assert.Equal(PriceVerdict.Allowed, SalePolicy.ForSale(1m, lines.Label, lines.Red, 0m, isOwner: false).Verdict);
    }

    [Fact]
    public void WithNoRate_AGramBasedPieceCannotBeCosted_AndIsNotRefusedForIt()
    {
        var lines = ProductPriceGuard.LinesFor(Ring(), pureGoldRate: null, costCtx: null);

        Assert.Null(lines.Red);
        Assert.Null(lines.Label);
    }

    [Fact]
    public void AZeroMarginPiece_HasItsCostForALabel_SoTheTwoLinesCoincide()
    {
        // Worth pinning because at zero margin and zero latitude the floor IS the cost, and that is
        // where a rounding difference between the two ways of computing it shows up as a refusal of
        // exactly the price the screen printed.
        var lines = ProductPriceGuard.LinesFor(Ring(profitMargin: 0m), HasRate, costCtx: null);

        Assert.Equal(Cost, lines.Red);
        Assert.Equal(Cost, lines.Label);
        Assert.Equal(PriceVerdict.Allowed, SalePolicy.ForSale(Cost, lines.Label, lines.Red, 0m, isOwner: false).Verdict);
    }
}
