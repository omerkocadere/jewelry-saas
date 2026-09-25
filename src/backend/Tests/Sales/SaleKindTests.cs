using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// A fiş is of exactly one kind, and every leg on it either says which or says nothing.
/// </summary>
/// <remarks>
/// The refusals matter more than the acceptances: a mixed basket does not produce a wrong profit, it
/// produces a figure with no unit — has altın added to has gümüş, or to euros. The counter is told to
/// split the document instead.
/// </remarks>
public class SaleKindTests
{
    private static SaleKind? Product(PricingMode mode, MetalType? metal = null) => SaleKinds.OfProduct(mode, metal);

    private static Result<SaleKind> Kind(params SaleKind?[] legs) => SaleKinds.Of(legs);

    [Fact]
    public void AGoldRingSettledInCash_IsAGoldFis()
    {
        var kind = Kind(
            Product(PricingMode.GramBased, MetalType.Gold),
            SaleKinds.OfTender(TenderKind.Cash),
            SaleKinds.OfTender(TenderKind.ScrapGold)
        );

        Assert.Equal(SaleKind.Gold, kind.Value);
    }

    [Fact]
    public void ASilverBracelet_IsASilverFis()
    {
        var kind = Kind(Product(PricingMode.GramBased, MetalType.Silver), SaleKinds.OfTender(TenderKind.CreditCard));

        Assert.Equal(SaleKind.Silver, kind.Value);
    }

    [Fact]
    public void AWatch_IsAFixedCostFis()
    {
        var kind = Kind(Product(PricingMode.FixedCost), SaleKinds.OfTender(TenderKind.BankTransfer));

        Assert.Equal(SaleKind.FixedCost, kind.Value);
    }

    [Fact]
    public void AFisOfNothingButMoney_IsAGoldFis()
    {
        // Döviz bozdurma. A gold dealer's trade, and its margin is has altın — leaving it
        // unclassified would leave the commonest no-metal document with no profit figure at all.
        var kind = Kind(SaleKinds.OfTender(TenderKind.Cash), SaleKinds.OfValuable(ValuableKind.Cash));

        Assert.Equal(SaleKind.Gold, kind.Value);
    }

    [Fact]
    public void GoldWithSilver_IsRefused()
    {
        var kind = Kind(
            Product(PricingMode.GramBased, MetalType.Gold),
            Product(PricingMode.GramBased, MetalType.Silver)
        );

        Assert.Equal(SaleErrors.MixedKinds, kind.Error);
    }

    [Fact]
    public void MetalWithAFixedCostPiece_IsRefused()
    {
        var kind = Kind(Product(PricingMode.GramBased, MetalType.Gold), Product(PricingMode.FixedCost));

        Assert.Equal(SaleErrors.MixedKinds, kind.Error);
    }

    [Fact]
    public void AWatchPaidForInHurda_IsRefused()
    {
        // The shop would be taking gold against a lira cost, and the document would owe a profit
        // figure in two units at once.
        var kind = Kind(Product(PricingMode.FixedCost), SaleKinds.OfTender(TenderKind.ScrapGold));

        Assert.Equal(SaleErrors.MixedKinds, kind.Error);
    }

    [Fact]
    public void AWatchLeftOnAGoldGramAccount_IsRefused()
    {
        var kind = Kind(Product(PricingMode.FixedCost), SaleKinds.OfResidualUnit(SettlementUnit.PureGoldGram));

        Assert.Equal(SaleErrors.MixedKinds, kind.Error);
    }

    [Fact]
    public void AGoldFisLeavingASilverGramDebt_IsRefused()
    {
        var kind = Kind(
            Product(PricingMode.GramBased, MetalType.Gold),
            SaleKinds.OfResidualUnit(SettlementUnit.PureSilverGram)
        );

        Assert.Equal(SaleErrors.MixedKinds, kind.Error);
    }

    [Fact]
    public void ADebtCarriedInMoney_ConstrainsNothing()
    {
        Assert.Null(SaleKinds.OfResidualUnit(SettlementUnit.TRY));
        Assert.Null(SaleKinds.OfResidualUnit(SettlementUnit.GBP));
    }

    [Fact]
    public void AGoldGramDebt_BelongsToAGoldFis()
    {
        var kind = Kind(
            Product(PricingMode.GramBased, MetalType.Gold),
            SaleKinds.OfResidualUnit(SettlementUnit.PureGoldGram)
        );

        Assert.Equal(SaleKind.Gold, kind.Value);
    }

    /// <summary>
    /// Every money tender fits every kind of fiş — that is what lets a watch be paid for at all.
    /// </summary>
    [Theory]
    [InlineData(TenderKind.Cash)]
    [InlineData(TenderKind.CreditCard)]
    [InlineData(TenderKind.BankTransfer)]
    public void MoneyTenders_ConstrainNothing(TenderKind tender)
    {
        Assert.Null(SaleKinds.OfTender(tender));
    }

    /// <summary>
    /// A tender is classified by its substance, not by the button the seller pressed.
    /// </summary>
    [Theory]
    [InlineData(TenderKind.ScrapGold, SaleKind.Gold)]
    [InlineData(TenderKind.GoldCoin, SaleKind.Gold)]
    [InlineData(TenderKind.GoldBar, SaleKind.Gold)]
    [InlineData(TenderKind.SilverBar, SaleKind.Silver)]
    public void MetalTenders_NameTheirOwnRegister(TenderKind tender, SaleKind expected)
    {
        Assert.Equal(expected, SaleKinds.OfTender(tender));
    }

    [Fact]
    public void AGramBasedRowWithNoMetalType_ConstrainsNothing()
    {
        // A stale card must not close the counter; the leg it produces is simply unvalued, which
        // leaves the fiş uncomputed rather than refused.
        Assert.Null(Product(PricingMode.GramBased));
    }
}
