using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// Pins the rules the day summary is built on: lira and metal are never added to each other, and the
/// has it prints is the has the fişler were valued at, per register, all or nothing.
/// </summary>
/// <remarks>
/// <para>The screen reported <b>"Satış ₺102.000 · Tahsilat ₺102.000"</b> on a day that sold one ring
/// for ₺42.000 and bought one hurda for ₺60.000. Both totals were real sums of real lines and neither
/// was a fact about the day: the fiş's two sides are what the drawer gave and what it took, and a
/// purchase fills them the other way round from a sale, so each total held a sale and a purchase at
/// once. That day is the fixture below, end to end.</para>
///
/// <para>The rows are hand-built rather than driven through <c>SaleDocument</c>: this is the split and
/// its job is to sort and add up what SQL already grouped. Whether a reader may see a has, and whether
/// every line in a group was valued, is decided before a group gets here — the handler's side of that
/// is pinned against a real server in <c>SalesSummaryQueryTests</c>.</para>
/// </remarks>
public class SaleFlowTests
{
    private static readonly Dictionary<int, string> NoBanks = [];

    private const FineMetal Gold = FineMetal.Gold;
    private const FineMetal Silver = FineMetal.Silver;

    /// <summary>The ring: a barcoded piece off a gold fiş, ₺42.000, valued at 5,200 has.</summary>
    private static ItemLineGroup TheRing => new(Kind: null, Gold, LineCount: 1, Amount: 42_000m, Fine: 5.200m);

    /// <summary>The ₺60.000 counted out of the drawer to pay for the hurda. Money, and no has at all.</summary>
    private static ItemLineGroup TheCashPaidOut =>
        new(ValuableKind.Cash, Gold, LineCount: 1, Amount: 60_000m, Fine: 8.571m);

    /// <summary>The ₺42.000 the ring's buyer handed over.</summary>
    private static TenderLineGroup TheCashTakenIn =>
        new(TenderKind.Cash, SettlementVaultId: null, Gold, 1, 42_000m, 42_000m, 42_000m, Fine: 6.000m);

    /// <summary>The hurda that came in for it: ₺60.000, valued at 9,690 has.</summary>
    private static TenderLineGroup TheHurda =>
        new(TenderKind.Gold, SettlementVaultId: null, Gold, 1, 60_000m, 60_000m, 60_000m, Fine: 9.690m);

    private static TenderLineGroup Tender(
        TenderKind kind,
        FineMetal? metal,
        decimal amount,
        decimal? fine,
        int lines = 1
    ) => new(kind, SettlementVaultId: null, metal, lines, amount, amount, amount, fine);

    private static FineTotalDto GoldHas(decimal? amount) => new(SettlementUnit.PureGoldGram, amount);

    private static FineTotalDto SilverHas(decimal? amount) => new(SettlementUnit.PureSilverGram, amount);

    // ── The line that broke the screen ────────────────────────────────────────

    [Fact]
    public void CashCountedOutForAHurda_IsMoneyPaidAndNotASale()
    {
        var (paid, sold) = SaleFlow.SplitItems([TheRing, TheCashPaidOut]);

        Assert.Equal(60_000m, paid.Amount);

        // And it is nowhere in what was sold. Added there, the day claimed ₺102.000 of sales on one
        // ring — the total that started all of this. Its has is the money's, not goods'.
        Assert.Equal(42_000m, sold.Amount);
        Assert.Equal([GoldHas(5.200m)], sold.Fine);
        Assert.Equal(GoodsKind.Product, Assert.Single(sold.Rows).Kind);
    }

    [Fact]
    public void TheMoneyPaidOut_CountsItsPayoutsBecauseNothingElseTellsThemApart()
    {
        // The paid side carries no breakdown — money leaves the drawer one way, so a list under it
        // would repeat the figure above. The count is the part that is not a repeat: one hurda paid
        // ₺60.000 and three paid ₺20.000 each read identically without it.
        var (one, _) = SaleFlow.SplitItems([TheCashPaidOut]);
        var (three, _) = SaleFlow.SplitItems([
            new ItemLineGroup(ValuableKind.Cash, Gold, LineCount: 2, Amount: 40_000m, Fine: 5.714m),
            new ItemLineGroup(ValuableKind.Cash, Silver, LineCount: 1, Amount: 20_000m, Fine: 333.333m),
        ]);

        Assert.Equal(one.Amount, three.Amount);
        Assert.Equal(1, one.LineCount);
        Assert.Equal(3, three.LineCount);
    }

    [Fact]
    public void AHurdaTakenIn_IsGoodsBoughtAndNotTakings()
    {
        var (received, bought) = SaleFlow.SplitTenders([TheCashTakenIn, TheHurda], NoBanks);

        // The tenant was paid ₺42.000. The hurda settled the rest of the fiş and is not money.
        Assert.Equal(42_000m, received.Amount);
        Assert.Equal(TenderKind.Cash, Assert.Single(received.ByInstrument).TenderKind);

        Assert.Equal(60_000m, bought.Amount);
        Assert.Equal([GoldHas(9.690m)], bought.Fine);
        Assert.Equal(GoodsKind.Gold, Assert.Single(bought.Rows).Kind);
    }

    [Fact]
    public void TheDayThatReadOneHundredAndTwoThousandBothWays_StatesFourFiguresInstead()
    {
        var (paid, sold) = SaleFlow.SplitItems([TheRing, TheCashPaidOut]);
        var (received, bought) = SaleFlow.SplitTenders([TheCashTakenIn, TheHurda], NoBanks);

        // Money: taken 42.000, paid 60.000, so the drawer is 18.000 lighter. A buying day, said plainly.
        Assert.Equal(42_000m, received.Amount);
        Assert.Equal(60_000m, paid.Amount);

        // Goods: 5,200 has out, 9,690 in, so the tenant is 4,490 heavier in goods. Neither figure is in
        // the pair above it, and no figure on this day is ₺102.000.
        Assert.Equal([GoldHas(4.490m)], SaleFlow.Net(sold, bought));
    }

    // ── Sorting money from goods ──────────────────────────────────────────────

    [Fact]
    public void CardAndHavale_AreMoneyEvenThoughTheDrawerNeverSeesThem()
    {
        // The rail is not the substance. Card money is at the bank and still money — booking it as
        // goods would put a card slip in the day's goods.
        var (received, bought) = SaleFlow.SplitTenders(
            [
                new TenderLineGroup(TenderKind.CreditCard, 7, Gold, 1, 10_000m, 10_000m, 9_750m, 1.393m),
                new TenderLineGroup(TenderKind.BankTransfer, 7, Gold, 1, 5_000m, 5_000m, 5_000m, 0.714m),
            ],
            new Dictionary<int, string> { [7] = "Garanti TL" }
        );

        Assert.Equal(15_000m, received.Amount);
        Assert.Empty(bought.Rows);
        Assert.Empty(bought.Fine);

        // And the account split survives the sort — it is the reason the money side keeps its rows.
        Assert.All(received.ByInstrument, total => Assert.NotEmpty(total.ByBank));

        // What the tenant swallowed on the card, folded from those same rows: 10.000 rung up, 9.750
        // banked. The havale contributes nothing, so the subtraction names the card by itself.
        Assert.Equal(250m, received.CommissionBorne);
    }

    [Fact]
    public void MoneyArrivingOnFislerOfDifferentKinds_IsStillOneRowPerInstrumentAndAccount()
    {
        // SQL splits the tenders by the fiş's register as well, because the goods need it. Money does
        // not: a card slip on a gold fiş and one on a watch fiş are two lines on the same statement,
        // and two rows for the same account would send the reconciliation hunting a second terminal.
        var (received, _) = SaleFlow.SplitTenders(
            [
                new TenderLineGroup(TenderKind.CreditCard, 7, Gold, 1, 10_000m, 10_250m, 10_000m, 1.429m),
                new TenderLineGroup(TenderKind.CreditCard, 7, null, 2, 6_000m, 6_000m, 5_850m, null),
            ],
            new Dictionary<int, string> { [7] = "Garanti TL" }
        );

        var card = Assert.Single(received.ByInstrument);
        var account = Assert.Single(card.ByBank);

        Assert.Equal(3, account.LineCount);
        Assert.Equal(16_000m, account.Amount);
        Assert.Equal(16_250m, account.Charged);
        Assert.Equal(15_850m, account.Net);
    }

    [Fact]
    public void EveryMetalTender_LandsInGoodsUnderItsOwnKind()
    {
        var (received, bought) = SaleFlow.SplitTenders(
            [
                Tender(TenderKind.Gold, Gold, 60_000m, 9.690m),
                Tender(TenderKind.GoldCoin, Gold, 21_800m, 3.210m, lines: 2),
                Tender(TenderKind.SilverBar, Silver, 1_200m, 19.980m),
            ],
            NoBanks
        );

        Assert.Empty(received.ByInstrument);
        Assert.Equal(0m, received.Amount);

        Assert.Equal([GoodsKind.Gold, GoodsKind.GoldCoin, GoodsKind.SilverBar], bought.Rows.Select(r => r.Kind));
    }

    /// <summary>Gold by weight is one kind at every karat, so two groups of it are one row — not one per karat.</summary>
    [Fact]
    public void GoldTakenInTwice_IsOneGoodsRow()
    {
        var (_, bought) = SaleFlow.SplitTenders(
            [Tender(TenderKind.Gold, Gold, 60_000m, 9.690m), Tender(TenderKind.Gold, Gold, 7_000m, 1.000m)],
            NoBanks
        );

        var row = Assert.Single(bought.Rows);
        Assert.Equal(GoodsKind.Gold, row.Kind);
        Assert.Equal(67_000m, row.Amount);
        Assert.Equal(10.690m, row.Fine);
    }

    [Fact]
    public void ACoinGivenAsChange_IsGoodsSoldRatherThanMoneyPaid()
    {
        // A takas: the customer's hurda is settled with a çeyrek and the rest in cash. The coin left
        // the tenant and is a sale; only the cash beside it is money.
        var (paid, sold) = SaleFlow.SplitItems([
            new ItemLineGroup(ValuableKind.GoldCoin, Gold, 1, 10_800m, 1.605m),
            new ItemLineGroup(ValuableKind.Cash, Gold, 1, 4_200m, 0.600m),
        ]);

        Assert.Equal(4_200m, paid.Amount);
        Assert.Equal(10_800m, sold.Amount);
        Assert.Equal(GoodsKind.GoldCoin, Assert.Single(sold.Rows).Kind);
        Assert.Equal([GoldHas(1.605m)], sold.Fine);
    }

    // ── Has, per register ─────────────────────────────────────────────────────

    [Fact]
    public void SilverIsCountedInHasGumus_AndNeverAddedToGold()
    {
        var (_, bought) = SaleFlow.SplitTenders(
            [Tender(TenderKind.Gold, Gold, 10_000m, 1.482m), Tender(TenderKind.SilverBar, Silver, 2_697m, 49.950m)],
            NoBanks
        );

        Assert.Equal([GoldHas(1.482m), SilverHas(49.950m)], bought.Fine);

        var silver = bought.Rows.Single(r => r.Kind == GoodsKind.SilverBar);
        Assert.Equal(SettlementUnit.PureSilverGram, silver.FineUnit);
        Assert.Equal(49.950m, silver.Fine);
    }

    [Fact]
    public void PiecesAreSplitByRegister_AndAWatchCarriesNoHas()
    {
        // A gold ring, a silver bracelet and a watch are three different questions. One "Ürün" row
        // would add grams of two metals, and give the watch a has it does not have.
        var (_, sold) = SaleFlow.SplitItems([
            new ItemLineGroup(null, Gold, 1, 12_000m, 1.714m),
            new ItemLineGroup(null, Silver, 1, 3_000m, 45.000m),
            new ItemLineGroup(null, null, 1, 9_000m, null),
        ]);

        Assert.Equal(3, sold.Rows.Count);
        Assert.All(sold.Rows, row => Assert.Equal(GoodsKind.Product, row.Kind));

        var watch = sold.Rows.Single(r => r.FineUnit is null);
        Assert.Null(watch.Fine);
        Assert.Equal(9_000m, watch.Amount);

        // The side's has names only the registers that have one; the watch's money is still counted.
        Assert.Equal([GoldHas(1.714m), SilverHas(45.000m)], sold.Fine);
        Assert.Equal(24_000m, sold.Amount);
    }

    [Fact]
    public void OneUnvaluedGroup_LeavesItsRowItsRegisterAndTheNetUnknown_AndNothingElse()
    {
        // A çeyrek whose catalog row is gone could not be valued. A partial sum would print a figure
        // that looks like the day's gold and is not; the silver beside it is untouched.
        var (_, bought) = SaleFlow.SplitTenders(
            [
                Tender(TenderKind.Gold, Gold, 10_000m, 1.482m),
                Tender(TenderKind.GoldCoin, Gold, 11_000m, null),
                Tender(TenderKind.SilverBar, Silver, 2_697m, 49.950m),
            ],
            NoBanks
        );
        var (_, sold) = SaleFlow.SplitItems([new ItemLineGroup(null, Gold, 1, 12_000m, 1.714m)]);

        Assert.Null(bought.Rows.Single(r => r.Kind == GoodsKind.GoldCoin).Fine);
        Assert.Equal(1.482m, bought.Rows.Single(r => r.Kind == GoodsKind.Gold).Fine);
        Assert.Equal([GoldHas(null), SilverHas(49.950m)], bought.Fine);

        Assert.Equal([GoldHas(null), SilverHas(49.950m)], SaleFlow.Net(sold, bought));
    }

    [Fact]
    public void AWithheldHas_ArrivesAsUnknownEverywhere_WhileTheMoneyStays()
    {
        // The handler passes a seller nothing but nulls; the fold must not turn them into noughts.
        var (_, sold) = SaleFlow.SplitItems([new ItemLineGroup(null, Gold, 2, 24_000m, null)]);
        var (_, bought) = SaleFlow.SplitTenders([Tender(TenderKind.Gold, Gold, 10_000m, null)], NoBanks);

        Assert.Equal(24_000m, sold.Amount);
        Assert.Equal(2, Assert.Single(sold.Rows).LineCount);
        Assert.Equal([GoldHas(null)], sold.Fine);
        Assert.Equal([GoldHas(null)], SaleFlow.Net(sold, bought));
    }

    [Fact]
    public void ARegisterOneSideNeverTouched_NetsAgainstANought()
    {
        // Silver bought and none sold is silver the tenant gained, not an unknown.
        var (_, sold) = SaleFlow.SplitItems([new ItemLineGroup(null, Gold, 1, 12_000m, 1.714m)]);
        var (_, bought) = SaleFlow.SplitTenders([Tender(TenderKind.SilverBar, Silver, 2_697m, 49.950m)], NoBanks);

        Assert.Equal([GoldHas(-1.714m), SilverHas(49.950m)], SaleFlow.Net(sold, bought));
    }

    // ── The fold ──────────────────────────────────────────────────────────────

    [Fact]
    public void ASidesTotals_AlwaysAddUpToTheRowsPrintedUnderThem()
    {
        // The rule the whole one-pass grouping exists to guarantee. A heading its own breakdown
        // contradicts sends the reader hunting a line that is not missing.
        var (_, bought) = SaleFlow.SplitTenders(
            [
                Tender(TenderKind.Gold, Gold, 60_000m, 9.690m, lines: 3),
                Tender(TenderKind.GoldCoin, Gold, 21_800m, 3.210m, lines: 2),
            ],
            NoBanks
        );

        Assert.Equal(bought.Amount, bought.Rows.Sum(r => r.Amount));
        Assert.Equal(bought.Fine.Single().Amount, bought.Rows.Sum(r => r.Fine));
        Assert.Equal(5, bought.Rows.Sum(r => r.LineCount));
    }

    [Fact]
    public void OneKindArrivingInSeveralGroups_ComesBackAsOneRow()
    {
        // SQL groups the tenders by account as well as instrument, so a kind can reach the fold more
        // than once. Two hurda rows on one screen would read as two different things.
        var (_, bought) = SaleFlow.SplitTenders(
            [Tender(TenderKind.Gold, Gold, 60_000m, 9.690m), Tender(TenderKind.Gold, Gold, 14_000m, 2.000m, lines: 2)],
            NoBanks
        );

        var row = Assert.Single(bought.Rows);

        Assert.Equal(74_000m, row.Amount);
        Assert.Equal(11.690m, row.Fine);
        Assert.Equal(3, row.LineCount);
    }

    [Fact]
    public void GoodsRows_ComeBackByMoneyRatherThanByMetal()
    {
        // The rows are in two metals and none, and only the money is one unit across all of them —
        // ordering on has would put forty grams of silver above a gram of gold worth six times more.
        var (_, bought) = SaleFlow.SplitTenders(
            [Tender(TenderKind.Gold, Gold, 7_000m, 1.000m), Tender(TenderKind.SilverBar, Silver, 40_000m, 666.000m)],
            NoBanks
        );

        Assert.Equal([GoodsKind.SilverBar, GoodsKind.Gold], bought.Rows.Select(r => r.Kind));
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
        Assert.Empty(bought.Fine);
        Assert.Equal(0m, bought.Amount);

        Assert.NotEmpty(sold.Rows);
        Assert.NotEmpty(received.ByInstrument);
    }

    // ── The classification itself ─────────────────────────────────────────────

    [Fact]
    public void EveryTenderKind_IsEitherMoneyOrGoodsAndNeverThrows()
    {
        // A tender added to the enum without a substance would throw here rather than in a tenant's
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
