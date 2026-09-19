using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Tests.Products;

/// <summary>
/// What <see cref="Product.MarkSold"/> seals, and that nothing afterwards can move it.
/// </summary>
/// <remarks>
/// <para><b>One rule, asserted against the rule itself.</b> Every figure in this file is checked
/// against <see cref="ProductCost"/> called on the same card rather than against a literal, so the
/// pin holds whatever the arithmetic is — drop işçilik from one side and the two diverge. The worked
/// example is spelled out once, on the ring, to catch the case where both sides move together.</para>
///
/// <para>No database: the seal is a domain write over five columns the card already carries, and the
/// point of putting it on the entity was that no caller supplies it.</para>
/// </remarks>
public class SoldHasSealTests
{
    private static readonly DateTimeOffset SoldOn = new(2026, 9, 15, 10, 0, 0, TimeSpan.Zero);

    /// <summary>Two grams of 14K at 272 milyem: <c>(0,272 + 0,585) × 2,00 = 1,714</c>.</summary>
    private const decimal RingHas = 1.714m;

    private static Product Ring() =>
        new()
        {
            Code = "YUZ-0001",
            State = ProductState.Active,
            PricingMode = PricingMode.GramBased,
            MetalType = MetalType.Gold,
            Purity = Karat.Karat14,
            GrossWeight = 2.00m,
            NetWeight = 2.00m,
            Workmanship = 0.272m,
        };

    private static Product Chain() =>
        new()
        {
            Code = "KLY-0001",
            State = ProductState.Active,
            PricingMode = PricingMode.GramBased,
            MetalType = MetalType.Silver,
            Purity = Karat.Silver925,
            GrossWeight = 40.00m,
            NetWeight = 40.00m,
            Workmanship = 0.120m,
        };

    private static Product Watch() =>
        new()
        {
            Code = "SAT-0001",
            State = ProductState.Active,
            PricingMode = PricingMode.FixedCost,
            FixedCostInfo = new FixedCostInfo(100m, DisplayCurrency.EUR),
        };

    private static void Sell(Product product) =>
        product.MarkSold(12_000m, DisplayCurrency.TRY, SoldOn, sellerId: 4, sellerFullName: "Ayşe");

    [Fact]
    public void AGoldPiece_SealsTheHasItsFisWouldCountItAt()
    {
        var ring = Ring();

        Sell(ring);

        Assert.Equal(RingHas, ring.SoldFineValue);
        Assert.Equal(ProductCost.PureGoldOf(ring), ring.SoldFineValue);
    }

    [Fact]
    public void ASilverPiece_SealsHasGumus_InTheSameColumn()
    {
        // One column, and the register is the card's own metal — a reader asks MetalType, exactly as it
        // does for the figure a fiş seals on its leg. Nothing here converts one register into the other.
        var chain = Chain();

        Sell(chain);

        Assert.Equal(ProductCost.PureSilverOf(chain), chain.SoldFineValue);
        Assert.Null(ProductCost.PureGoldOf(chain));
    }

    [Fact]
    public void AWatch_SealsNothing_BecauseItCarriesNoHasByItsNature()
    {
        var watch = Watch();

        Sell(watch);

        // Null, never nought: a fixed-cost piece earns money in its own currency, and a zero here
        // would report it as a piece given away.
        Assert.Null(watch.SoldFineValue);
        Assert.Equal(12_000m, watch.SoldPrice);
    }

    /// <summary>Each field the has spends, missing on its own. <c>decimal</c> rules out InlineData.</summary>
    public static TheoryData<Karat?, decimal?, decimal?> HalfFinishedCards() =>
        new()
        {
            { null, 2.00m, 0.272m },
            { Karat.Karat14, null, 0.272m },
            { Karat.Karat14, 2.00m, null },
        };

    [Theory]
    [MemberData(nameof(HalfFinishedCards))]
    public void ACardNobodyFinished_SealsNothingAndStaysHonestlyUnvalued(
        Karat? purity,
        decimal? netWeight,
        decimal? workmanship
    )
    {
        var ring = Ring();
        ring.Purity = purity;
        ring.NetWeight = netWeight;
        ring.Workmanship = workmanship;

        Sell(ring);

        Assert.Null(ring.SoldFineValue);
        Assert.Equal(ProductState.Sold, ring.State);
    }

    [Fact]
    public void AnIscilikRaisedAfterTheSale_DoesNotRestateWhatTheSaleCounted()
    {
        // The whole reason this is a column. The card stays editable and the sale does not.
        var ring = Ring();
        Sell(ring);

        ring.Workmanship = 0.500m;

        Assert.Equal(RingHas, ring.SoldFineValue);
        Assert.Equal(2.170m, ProductCost.PureGoldOf(ring));
    }

    [Fact]
    public void CorrectingThePrice_LeavesTheSealAndTheRestOfTheStampAlone()
    {
        var ring = Ring();
        Sell(ring);
        // The likeliest moment for somebody to have edited the card as well as the price.
        ring.Workmanship = 0.500m;

        ring.CorrectSalePrice(13_500m, DisplayCurrency.USD);

        Assert.Equal(13_500m, ring.SoldPrice);
        Assert.Equal(DisplayCurrency.USD, ring.SoldCurrencyCode);
        Assert.Equal(RingHas, ring.SoldFineValue);
        Assert.Equal(SoldOn, ring.SoldAt);
        Assert.Equal(4, ring.SoldByUserId);
    }

    [Fact]
    public void APieceComingBackToStock_LosesTheSealWithTheRestOfTheStamp()
    {
        // The seal belongs to a sale that no longer exists. Left behind it would be read as this
        // piece's has by the next report that finds a SoldAt on the row — and worse, it would survive
        // into the next sale and report that one at the old figure.
        var ring = Ring();
        Sell(ring);

        ring.ReturnToStock();

        Assert.Equal(ProductState.Active, ring.State);
        Assert.Null(ring.SoldFineValue);
        Assert.Null(ring.SoldPrice);
        Assert.Null(ring.SoldCurrencyCode);
        Assert.Null(ring.SoldAt);
        Assert.Null(ring.SoldByUserId);
        Assert.Null(ring.SoldByUserFullName);
    }

    [Fact]
    public void ClearingTheStamp_LeavesTheStateToItsCaller()
    {
        // A card created as a draft: the stamp has to start empty and Active would be the wrong state
        // to force.
        var ring = Ring();
        Sell(ring);
        ring.State = ProductState.Draft;

        ring.ClearSaleStamp();

        Assert.Equal(ProductState.Draft, ring.State);
        Assert.Null(ring.SoldFineValue);
        Assert.Null(ring.SoldAt);
    }

    [Fact]
    public void SellingAgainAfterAnEdit_SealsWhatTheCardSaysThatTime()
    {
        var ring = Ring();
        Sell(ring);
        ring.ReturnToStock();
        ring.Workmanship = 0.500m;

        Sell(ring);

        Assert.Equal(2.170m, ring.SoldFineValue);
    }
}
