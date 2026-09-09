using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// What a fiş may not be: a document that gives and takes the same thing.
/// </summary>
/// <remarks>
/// <para><b>The figure this protects.</b> ₺1.000 out and ₺1.000 back on one fiş leaves the drawer
/// exactly where it started and books 0,012 Has of earnings — the outgoing leg relieved at the
/// average, the returning leg lifting that same average back. It reaches the profit report through
/// <c>SaleDocument.DrawerProfitPureGold</c>, so a shop could read a better day out of a transaction
/// that never happened.</para>
///
/// <para>Nothing in the arithmetic is wrong, and <c>VaultPositionMathTests</c> proves the total is
/// bounded. What is wrong is the document: it describes an exchange that no counter performs.</para>
/// </remarks>
public class SaleLinesTests
{
    private static SaleItemInput Gives(ValuableKind kind, SettlementUnit? currency = null, Karat? purity = null) =>
        new(null, kind, currency, purity, null, 1m, PriceBasis.Lot, 1_000m, null);

    private static SaleItemInput GivesProduct(int productId) =>
        new(productId, null, null, null, null, 1m, PriceBasis.Lot, 1_000m, null);

    private static SaleTenderInput Takes(TenderKind kind, SettlementUnit? currency = null, Karat? purity = null) =>
        new(kind, currency, purity, null, 1m, PriceBasis.Lot, 1_000m, null, null, null, null, null);

    /// <summary>⭐ The wash: the same lira leaves and comes back, and the drawer never moved.</summary>
    [Fact]
    public void CashGivenAndTakenOnOneDocument_IsFound()
    {
        var found = SaleLines.GivenAndTaken(
            [Gives(ValuableKind.Cash, SettlementUnit.TRY)],
            [Takes(TenderKind.Cash, SettlementUnit.TRY)]
        );

        Assert.Equal([ValuableRef.Cash(SettlementUnit.TRY)], found);
    }

    /// <summary>An exchange gives one thing and takes another — the ordinary shape, and it passes.</summary>
    [Fact]
    public void GivingOneCurrencyAndTakingAnother_IsATrade()
    {
        Assert.Empty(
            SaleLines.GivenAndTaken(
                [Gives(ValuableKind.Cash, SettlementUnit.TRY)],
                [Takes(TenderKind.Cash, SettlementUnit.USD)]
            )
        );
    }

    /// <summary>The commonest fiş there is: a ring out, cash in. Nothing to find.</summary>
    [Fact]
    public void SellingAProductForCash_IsATrade()
    {
        Assert.Empty(
            SaleLines.GivenAndTaken([GivesProduct(7)], [Takes(TenderKind.Cash, SettlementUnit.TRY)])
        );
    }

    /// <summary>
    /// The takas this rule is accused of blocking, and does not: the shop pays out the difference in
    /// cash and takes scrap, which is two different valuables moving in two directions.
    /// </summary>
    [Fact]
    public void PayingCashForScrap_IsATrade()
    {
        Assert.Empty(
            SaleLines.GivenAndTaken(
                [Gives(ValuableKind.Cash, SettlementUnit.TRY)],
                [Takes(TenderKind.ScrapGold, purity: Karat.Karat22)]
            )
        );
    }

    /// <summary>
    /// A card charge is settled by the bank and never reaches a drawer, so it cannot pair with cash
    /// leaving one — there is no position for it to be measured against.
    /// </summary>
    [Theory]
    [InlineData(TenderKind.CreditCard)]
    [InlineData(TenderKind.BankTransfer)]
    public void ATenderThatNeverReachesTheDrawer_CannotPairWithOne(TenderKind rail)
    {
        Assert.Empty(
            SaleLines.GivenAndTaken(
                [Gives(ValuableKind.Cash, SettlementUnit.TRY)],
                [Takes(rail, SettlementUnit.TRY)]
            )
        );
    }

    /// <summary>Purity is part of the identity: 22K out and 14K in are two substances, not one.</summary>
    [Fact]
    public void TwoKaratsOfTheSameMetal_AreTwoValuables()
    {
        Assert.Empty(
            SaleLines.GivenAndTaken(
                [Gives(ValuableKind.GoldBar, purity: Karat.Karat22)],
                [Takes(TenderKind.GoldBar, purity: Karat.Karat14)]
            )
        );
    }

    /// <summary>Every colliding valuable is named once, so a message can list them all.</summary>
    [Fact]
    public void ManyCollisions_AreReportedOnceEach()
    {
        var found = SaleLines.GivenAndTaken(
            [
                Gives(ValuableKind.Cash, SettlementUnit.TRY),
                Gives(ValuableKind.Cash, SettlementUnit.TRY),
                Gives(ValuableKind.Cash, SettlementUnit.USD),
            ],
            [Takes(TenderKind.Cash, SettlementUnit.TRY), Takes(TenderKind.Cash, SettlementUnit.USD)]
        );

        Assert.Equal(2, found.Count);
    }

    [Fact]
    public void ADocumentWithNoLines_HasNothingToFind()
    {
        Assert.Empty(SaleLines.GivenAndTaken(null, null));
        Assert.Empty(SaleLines.GivenAndTaken([], []));
    }
}
