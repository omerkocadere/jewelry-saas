using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Tests.Products;

/// <summary>
/// What a piece cost the tenant, and what it is meant to fetch.
/// </summary>
/// <remarks>
/// <para>Pins the jeweler's own arithmetic: <c>işçilik + milyem</c>, times the net weight. A 14 ayar
/// piece at 100 milyem of labour is <c>0,100 + 0,585 = 0,685</c> per gram, and that is the number an
/// owner will check by hand before believing anything else this module says.</para>
///
/// <para><b>Null is the interesting answer here, not zero.</b> Every case that cannot be costed in has
/// returns null so the line is excluded from the profit fold and counted; a zero would report the whole
/// sale price as profit, which reads as a very good day.</para>
/// </remarks>
public class ProductCostTests
{
    private static Product Ring(
        decimal? netWeight = 2.00m,
        decimal? workmanship = 0.100m,
        Karat? purity = Karat.Karat14,
        MetalType? metal = MetalType.Gold,
        decimal profitMargin = 30.00m
    ) =>
        new()
        {
            PricingMode = PricingMode.GramBased,
            MetalType = metal,
            Purity = purity,
            GrossWeight = netWeight,
            NetWeight = netWeight,
            Workmanship = workmanship,
            ProfitMargin = profitMargin,
        };

    [Fact]
    public void AGramBasedGoldPiece_CostsItsFinenessPlusItsLabour()
    {
        // 14 ayar, 2,00 gr, 100 milyem işçilik. (0,100 + 0,585) × 2,00.
        Assert.Equal(1.370m, ProductCost.PureGoldOf(Ring()));
    }

    [Fact]
    public void TheTarget_IsTheCostPlusTheMargin()
    {
        var cost = ProductCost.PureGoldOf(Ring());

        // 1,370 × 1,30 — the label figure.
        Assert.Equal(1.781m, ProductCost.TargetFineOf(cost!.Value, 30.00m));
    }

    [Fact]
    public void NoRateTakesPartInAGoldPiecesCost()
    {
        // The whole reason PureGoldOf exists beside MoneyOf: the gram rate a gold piece is priced off
        // IS the has rate, so a money round trip would multiply and divide by the same number and pay
        // two roundings for it. This test is what stops someone "simplifying" the two into one.
        Assert.Equal(1.370m, ProductCost.PureGoldOf(Ring()));
        Assert.Equal(1.370m, ProductCost.PureGoldOf(Ring()));
    }

    [Fact]
    public void ASilverPiece_HasNoCostInGold()
    {
        // 925 grams of silver are not 925 grams of anything gold. Answering in has here is the mistake
        // that once put a whole silver drawer into the tenant's gold position.
        Assert.Null(ProductCost.PureGoldOf(Ring(purity: Karat.Silver925, metal: MetalType.Silver)));
    }

    [Fact]
    public void ASilverPiece_IsCostedInHasGumus_WithNoRate()
    {
        // 45 g of 925 with 75 milyem of labour: (0,075 + 0,925) × 45 = 45,000 has gümüş — the figure its
        // fiş counts it at, and nothing gold.
        var bracelet = Ring(netWeight: 45.00m, workmanship: 0.075m, purity: Karat.Silver925, metal: MetalType.Silver);

        Assert.Equal(45.000m, ProductCost.PureSilverOf(bracelet));
        Assert.Null(ProductCost.PureSilverOf(Ring()));
    }

    [Fact]
    public void AFixedCostPiece_HasNoIntrinsicGoldToCost()
    {
        var watch = new Product
        {
            PricingMode = PricingMode.FixedCost,
            FixedCostInfo = new FixedCostInfo(18_000m, DisplayCurrency.TRY),
            ProfitMargin = 25.00m,
        };

        Assert.Null(ProductCost.PureGoldOf(watch));

        // It still has a cost — in money, which is the bridge the sale handler crosses at the fiş's
        // sealed rate. Conversion factor 1: the cost is already in the display currency.
        Assert.Equal(
            18_000m,
            ProductCost.MoneyOf(PricingMode.FixedCost, null, null, null, fixedCost: 18_000m, rate: 1m)
        );
    }

    [Fact]
    public void APieceMissingAFieldItsModeNeeds_IsNotCosted()
    {
        // Half-entered rows exist: a gram-based product saved before işçilik was mandatory. Guessing
        // zero labour would quietly overstate every sale of it.
        Assert.Null(ProductCost.PureGoldOf(Ring(workmanship: null)));
        Assert.Null(ProductCost.PureGoldOf(Ring(netWeight: null)));
        Assert.Null(ProductCost.PureGoldOf(Ring(purity: null)));
    }

    [Fact]
    public void WithNoRate_TheMoneyCostIsUnknownRatherThanZero()
    {
        Assert.Null(ProductCost.MoneyOf(PricingMode.GramBased, Karat.Karat14, 2.00m, 0.100m, null, rate: null));
        Assert.Null(ProductCost.MoneyOf(PricingMode.GramBased, Karat.Karat14, 2.00m, 0.100m, null, rate: 0m));
    }

    [Fact]
    public void TheMoneyCost_IsThePriceWithoutTheMargin()
    {
        // 0,685 × 2,00 × 7.000 — the same 1,370 has, priced. The price screen multiplies this by
        // (1 + marj) and gets 12.467,00; nothing else may compute the cost separately.
        Assert.Equal(
            9_590m,
            ProductCost.MoneyOf(PricingMode.GramBased, Karat.Karat14, 2.00m, 0.100m, null, rate: 7_000m)
        );
    }

    /// <summary>
    /// The label is the money cost plus the margin, rounded once, to the kuruş, away from zero — the one
    /// statement of it. The figures are written out: a pin must not call the thing it pins.
    /// </summary>
    [Theory]
    // 9.590 × 1,30 — the ring above, as the price screen prints it.
    [InlineData(9_590, 30, 12_467.00)]
    // 9.973,6912 × 1,25 = 12.467,114 and 9.973,6928 × 1,25 = 12.467,116: a kuruş apart on the label.
    [InlineData(9_973.6912, 25, 12_467.11)]
    [InlineData(9_973.6928, 25, 12_467.12)]
    // A half kuruş goes up, not to even.
    [InlineData(100.005, 0, 100.01)]
    [InlineData(100.015, 0, 100.02)]
    public void TheLabel_IsTheMoneyCostPlusTheMargin_ToTheKurus(decimal moneyCost, decimal margin, decimal label) =>
        Assert.Equal(label, ProductCost.LabelOf(moneyCost, margin));
}
