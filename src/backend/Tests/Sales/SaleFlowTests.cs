using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// Pins the one rule the day summary is built on: lira and metal are never added to each other.
/// </summary>
/// <remarks>
/// <para>The screen reported <b>"Satış ₺102.000 · Tahsilat ₺102.000"</b> on a day that sold one ring
/// for ₺42.000 and bought one hurda for ₺60.000. Both totals were real sums of real lines and neither
/// was a fact about the day: the fiş's two sides are what the drawer gave and what it took, and a
/// purchase fills them the other way round from a sale, so each total held a sale and a purchase at
/// once. That day is the fixture below, end to end.</para>
///
/// <para>The rows are hand-built rather than driven through <c>SaleDocument</c>: this is the split and
/// its job is to sort and add up what SQL already grouped. What a line's amounts mean to each other is
/// pinned next door in <c>SaleDocumentLineTests</c>.</para>
/// </remarks>
public class SaleFlowTests
{
    private static readonly Dictionary<int, string> NoBanks = [];

    /// <summary>The ring: a barcoded piece, ₺42.000, 4,626 has leaving the shop.</summary>
    private static ItemLineGroup TheRing =>
        new(Kind: null, LineCount: 1, Amount: 42_000m, PureGoldGrams: 4.626m);

    /// <summary>The ₺60.000 counted out of the drawer to pay for the hurda. Money, and no has at all.</summary>
    private static ItemLineGroup TheCashPaidOut =>
        new(ValuableKind.Cash, LineCount: 1, Amount: 60_000m, PureGoldGrams: 0m);

    /// <summary>The ₺42.000 the ring's buyer handed over.</summary>
    private static TenderLineGroup TheCashTakenIn =>
        new(TenderKind.Cash, BankAccountId: null, 1, 42_000m, 42_000m, 42_000m, PureGoldGrams: 0m);

    /// <summary>The hurda that came in for it: ₺60.000, 9,990 has.</summary>
    private static TenderLineGroup TheHurda =>
        new(TenderKind.ScrapGold, BankAccountId: null, 1, 60_000m, 60_000m, 60_000m, PureGoldGrams: 9.990m);

    // ── The line that broke the screen ────────────────────────────────────────

    [Fact]
    public void CashCountedOutForAHurda_IsMoneyPaidAndNotASale()
    {
        var (paid, sold) = SaleFlow.SplitItems([TheRing, TheCashPaidOut]);

        Assert.Equal(60_000m, paid.Amount);

        // And it is nowhere in what was sold. Added there, the day claimed ₺102.000 of sales on one
        // ring — the total that started all of this.
        Assert.Equal(42_000m, sold.Amount);
        Assert.Equal(GoodsKind.Product, Assert.Single(sold.Rows).Kind);
    }

    [Fact]
    public void TheMoneyPaidOut_CountsItsPayoutsBecauseNothingElseTellsThemApart()
    {
        // The paid side carries no breakdown — money leaves the drawer one way, so a list under it
        // would repeat the figure above. The count is the part that is not a repeat: one hurda paid
        // ₺60.000 and three paid ₺20.000 each read identically without it.
        var (one, _) = SaleFlow.SplitItems([TheCashPaidOut]);
        var (three, _) = SaleFlow.SplitItems(
            [new ItemLineGroup(ValuableKind.Cash, LineCount: 3, Amount: 60_000m, PureGoldGrams: 0m)]
        );

        Assert.Equal(one.Amount, three.Amount);
        Assert.Equal(1, one.LineCount);
        Assert.Equal(3, three.LineCount);
    }

    [Fact]
    public void AHurdaTakenIn_IsGoodsBoughtAndNotTakings()
    {
        var (received, bought) = SaleFlow.SplitTenders([TheCashTakenIn, TheHurda], NoBanks);

        // The shop was paid ₺42.000. The hurda settled the rest of the fiş and is not money.
        Assert.Equal(42_000m, received.Amount);
        Assert.Equal(TenderKind.Cash, Assert.Single(received.ByInstrument).TenderKind);

        Assert.Equal(60_000m, bought.Amount);
        Assert.Equal(9.990m, bought.PureGoldGrams);
        Assert.Equal(GoodsKind.ScrapGold, Assert.Single(bought.Rows).Kind);
    }

    [Fact]
    public void TheDayThatReadOneHundredAndTwoThousandBothWays_StatesFourFiguresInstead()
    {
        var (paid, sold) = SaleFlow.SplitItems([TheRing, TheCashPaidOut]);
        var (received, bought) = SaleFlow.SplitTenders([TheCashTakenIn, TheHurda], NoBanks);

        // Money: taken 42.000, paid 60.000, so the drawer is 18.000 lighter. A buying day, said plainly.
        Assert.Equal(42_000m, received.Amount);
        Assert.Equal(60_000m, paid.Amount);
        Assert.Equal(-18_000m, received.Amount - paid.Amount);

        // Goods: 4,626 has out, 9,990 in, so the shop is 5,364 heavier. Neither figure is in the pair
        // above it, and no figure on this day is ₺102.000.
        Assert.Equal(4.626m, sold.PureGoldGrams);
        Assert.Equal(9.990m, bought.PureGoldGrams);
        Assert.Equal(5.364m, bought.PureGoldGrams - sold.PureGoldGrams);
    }

    // ── Sorting money from goods ──────────────────────────────────────────────

    [Fact]
    public void CardAndHavale_AreMoneyEvenThoughTheDrawerNeverSeesThem()
    {
        // The rail is not the substance. Card money is at the bank and still money — booking it as
        // goods would put a card slip in the day's metal position.
        var (received, bought) = SaleFlow.SplitTenders(
            [
                new TenderLineGroup(TenderKind.CreditCard, 7, 1, 10_000m, 10_000m, 9_750m, 0m),
                new TenderLineGroup(TenderKind.BankTransfer, 7, 1, 5_000m, 5_000m, 5_000m, 0m),
            ],
            new Dictionary<int, string> { [7] = "Garanti TL" }
        );

        Assert.Equal(15_000m, received.Amount);
        Assert.Empty(bought.Rows);

        // And the account split survives the sort — it is the reason the money side keeps its rows.
        Assert.All(received.ByInstrument, total => Assert.NotEmpty(total.ByBank));

        // What the shop swallowed on the card, folded from those same rows: 10.000 rung up, 9.750
        // banked. The havale contributes nothing, so the subtraction names the card by itself.
        Assert.Equal(250m, received.CommissionBorne);
    }

    [Fact]
    public void EveryMetalTender_LandsInGoodsUnderItsOwnKind()
    {
        var (received, bought) = SaleFlow.SplitTenders(
            [
                new TenderLineGroup(TenderKind.ScrapGold, null, 1, 60_000m, 60_000m, 60_000m, 9.990m),
                new TenderLineGroup(TenderKind.GoldCoin, null, 2, 21_800m, 21_800m, 21_800m, 3.213m),
                new TenderLineGroup(TenderKind.GoldBar, null, 1, 7_000m, 7_000m, 7_000m, 1.000m),
                new TenderLineGroup(TenderKind.ScrapSilver, null, 1, 900m, 900m, 900m, 0m),
                new TenderLineGroup(TenderKind.SilverBar, null, 1, 1_200m, 1_200m, 1_200m, 0m),
            ],
            NoBanks
        );

        Assert.Empty(received.ByInstrument);
        Assert.Equal(0m, received.Amount);

        Assert.Equal(
            [GoodsKind.ScrapGold, GoodsKind.GoldCoin, GoodsKind.GoldBar, GoodsKind.SilverBar, GoodsKind.ScrapSilver],
            bought.Rows.Select(r => r.Kind)
        );
    }

    [Fact]
    public void ACoinGivenAsChange_IsGoodsSoldRatherThanMoneyPaid()
    {
        // A takas: the customer's hurda is settled with a çeyrek and the rest in cash. The coin left
        // the shop and is a sale; only the cash beside it is money.
        var (paid, sold) = SaleFlow.SplitItems(
            [
                new ItemLineGroup(ValuableKind.GoldCoin, 1, 10_800m, 1.606m),
                new ItemLineGroup(ValuableKind.Cash, 1, 4_200m, 0m),
            ]
        );

        Assert.Equal(4_200m, paid.Amount);
        Assert.Equal(10_800m, sold.Amount);
        Assert.Equal(GoodsKind.GoldCoin, Assert.Single(sold.Rows).Kind);
    }

    // ── The fold ──────────────────────────────────────────────────────────────

    [Fact]
    public void ASidesTotals_AlwaysAddUpToTheRowsPrintedUnderThem()
    {
        // The rule the whole one-pass grouping exists to guarantee. A heading its own breakdown
        // contradicts sends the reader hunting a line that is not missing.
        var (_, bought) = SaleFlow.SplitTenders(
            [
                new TenderLineGroup(TenderKind.ScrapGold, null, 3, 60_000m, 60_000m, 60_000m, 9.990m),
                new TenderLineGroup(TenderKind.GoldCoin, null, 2, 21_800m, 21_800m, 21_800m, 3.213m),
            ],
            NoBanks
        );

        Assert.Equal(bought.Amount, bought.Rows.Sum(r => r.Amount));
        Assert.Equal(bought.PureGoldGrams, bought.Rows.Sum(r => r.PureGoldGrams));
        Assert.Equal(5, bought.Rows.Sum(r => r.LineCount));
    }

    [Fact]
    public void OneKindArrivingInSeveralGroups_ComesBackAsOneRow()
    {
        // SQL groups the money side by account as well as instrument, so a kind can reach the fold
        // more than once. Two hurda rows on one screen would read as two different things.
        var (_, bought) = SaleFlow.SplitTenders(
            [
                new TenderLineGroup(TenderKind.ScrapGold, null, 1, 60_000m, 60_000m, 60_000m, 9.990m),
                new TenderLineGroup(TenderKind.ScrapGold, null, 2, 14_000m, 14_000m, 14_000m, 2.000m),
            ],
            NoBanks
        );

        var row = Assert.Single(bought.Rows);

        Assert.Equal(74_000m, row.Amount);
        Assert.Equal(11.990m, row.PureGoldGrams);
        Assert.Equal(3, row.LineCount);
    }

    [Fact]
    public void GoodsRows_ComeBackByMoneyRatherThanByMetal()
    {
        // Silver holds no gold, so ordering on has would bury a silver counter under rows worth a
        // tenth of it — and leave the biggest line of the day off the bottom of a phone screen.
        var (_, bought) = SaleFlow.SplitTenders(
            [
                new TenderLineGroup(TenderKind.GoldBar, null, 1, 7_000m, 7_000m, 7_000m, 1.000m),
                new TenderLineGroup(TenderKind.ScrapSilver, null, 1, 40_000m, 40_000m, 40_000m, 0m),
            ],
            NoBanks
        );

        Assert.Equal([GoodsKind.ScrapSilver, GoodsKind.GoldBar], bought.Rows.Select(r => r.Kind));
    }

    [Fact]
    public void ADayWithNothingOnASide_IsAnEmptySideRatherThanARowOfZeroes()
    {
        // An all-cash sale buys nothing. The goods side is absent, which a screen can say; a row of
        // noughts is a claim that something happened and came to zero.
        var (paid, sold) = SaleFlow.SplitItems([TheRing]);
        var (received, bought) = SaleFlow.SplitTenders([TheCashTakenIn], NoBanks);

        Assert.Equal(0m, paid.Amount);
        Assert.Equal(0, paid.LineCount);
        Assert.Empty(bought.Rows);
        Assert.Equal(0m, bought.Amount);

        Assert.NotEmpty(sold.Rows);
        Assert.NotEmpty(received.ByInstrument);
    }

    [Fact]
    public void SilverBought_KeepsItsMoneyAndReportsNoGold()
    {
        // Zero has is the truth about silver, not a missing figure — the screen prints the money and
        // stays silent on the metal rather than showing a counter as worthless.
        var (_, bought) = SaleFlow.SplitTenders(
            [new TenderLineGroup(TenderKind.ScrapSilver, null, 1, 900m, 900m, 900m, 0m)],
            NoBanks
        );

        var row = Assert.Single(bought.Rows);

        Assert.Equal(900m, row.Amount);
        Assert.Equal(0m, row.PureGoldGrams);
    }

    // ── The classification itself ─────────────────────────────────────────────

    [Fact]
    public void EveryTenderKind_IsEitherMoneyOrGoodsAndNeverThrows()
    {
        // A tender added to the enum without a substance would throw here rather than in a shop's
        // day summary — the total map next door exists for the same reason.
        foreach (var kind in Enum.GetValues<TenderKind>())
        {
            var goods = kind.ToGoodsKind();

            Assert.Equal(kind is TenderKind.Cash or TenderKind.CreditCard or TenderKind.BankTransfer, goods is null);
        }
    }

    [Fact]
    public void EveryValuableKind_IsEitherMoneyOrGoodsAndNeverThrows()
    {
        foreach (var kind in Enum.GetValues<ValuableKind>())
            Assert.Equal(kind is ValuableKind.Cash, kind.ToGoodsKind() is null);
    }

    [Fact]
    public void ABarcodedLine_IsAProductRatherThanAnUnnamedValuable()
    {
        // Null Kind is how SaleDocumentItem says "barcoded": a line is a product or a valuable, never
        // both and never neither, so the null arm is the product arm rather than an unknown one.
        Assert.Equal(GoodsKind.Product, ((ValuableKind?)null).ItemToGoodsKind());
    }
}
