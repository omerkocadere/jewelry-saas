using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// Pins the document's balance arithmetic and what it classifies the document as.
/// </summary>
/// <remarks>
/// <para>Everything a fiş asserts about money reduces to one subtraction: what the customer took away
/// minus what they handed over is what they still owe. Get its sign backwards and the shop chases a
/// customer it owes money to — a balance that is wrong is still a perfectly valid number, so nothing
/// downstream can catch it.</para>
///
/// <para>The scenario numbers are the Nasip Kısmet call's own: a 100.000 TL set, paid part cash, part
/// card, part in çeyrek, part in scrap the customer brought in.</para>
/// </remarks>
public class SaleTotalsTests
{
    [Fact]
    public void APaidUpSale_LeavesNothingOnTheCurrentAccount()
    {
        // 100.000 set · 50.000 nakit + 25.000 kart + 2 çeyrek at 25.000.
        var totals = new SaleTotals(ItemsTotal: 100_000m, TendersTotal: 100_000m, PureGoldOut: 0m, PureGoldIn: 3.21m);

        Assert.Equal(0m, totals.CurrentAccountAmount);
        Assert.True(totals.IsSettled);
    }

    [Fact]
    public void AnUnderpaidSale_LeavesTheCustomerOwing()
    {
        // The call's second scenario: 100.000 sale, 30.000 of scrap in, 50.000 cash. 20.000 unpaid.
        var totals = new SaleTotals(100_000m, 80_000m, 0m, 34.55m);

        Assert.Equal(20_000m, totals.CurrentAccountAmount);
        Assert.False(totals.IsSettled);
    }

    [Fact]
    public void AnOverpaidDocument_LeavesTheShopOwing()
    {
        // A pure purchase: the customer brought 30.000 of scrap and took nothing away. Negative means
        // the shop owes — the same convention the current-account ledger runs on, not its opposite.
        var totals = new SaleTotals(0m, 30_000m, 0m, 34.55m);

        Assert.Equal(-30_000m, totals.CurrentAccountAmount);
        Assert.False(totals.IsSettled);
    }

    [Fact]
    public void PureGoldMovesBothWays_AndTheNetIsWhatTheShopGained()
    {
        // 3.21 g of çeyrek in, 12.40 g of set out. The shop is 9.19 g of has lighter, which is the
        // number a jeweler actually runs their business on.
        var totals = new SaleTotals(100_000m, 100_000m, PureGoldOut: 12.40m, PureGoldIn: 3.21m);

        Assert.Equal(-9.19m, totals.NetPureGold);
    }

    [Theory]
    [InlineData(true, false, SaleDocumentKind.Sale)]
    [InlineData(false, true, SaleDocumentKind.Purchase)]
    [InlineData(true, true, SaleDocumentKind.Mixed)]
    public void TheKind_ComesFromWhatIsOnTheDocument(bool hasItems, bool hasValuableTenders, SaleDocumentKind expected)
    {
        // Derived, never typed: a seller who has to pick "satış / alım / karma" from a list will
        // eventually pick the wrong one, and then a purchase reports as revenue.
        Assert.Equal(expected, SaleDocumentKindExtensions.Classify(hasItems, hasValuableTenders));
    }

    [Fact]
    public void APlainCashSale_IsASaleAndNotMixed()
    {
        // The trap this classification exists for. A cash sale has both items and tenders, but the
        // customer sold the shop nothing — "mixed" is about metal walking in, not about being paid.
        Assert.Equal(SaleDocumentKind.Sale, SaleDocumentKindExtensions.Classify(hasItems: true, hasValuableTenders: false));
    }

    [Fact]
    public void AnEmptyDocument_HasNoKind()
    {
        // Nothing bought and nothing sold is not a document. The command refuses it; this pins that
        // the classifier does not invent a kind for it either.
        Assert.Throws<ArgumentException>(() => SaleDocumentKindExtensions.Classify(false, false));
    }
}
