using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.StockPurchases;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.StockPurchases;

/// <summary>
/// What goods bought by weight owe their supplier: fine gold for the metal, and the labour in the unit
/// it was quoted in.
/// </summary>
/// <remarks>
/// The figures are the ones a wholesaler read out across the counter (2026-10-05), so each test is a
/// sentence he said: "atölyeden 1.200 gram 14 ayar aldım, 40 milyem işçilik", "veya 3 dolara aldım",
/// and the 18 ayar row of his own stock book.
/// </remarks>
public class StockPurchaseDebtTests
{
    private static StockPurchaseLine Line(Karat purity, decimal grams, decimal labourRate, SettlementUnit labourUnit) =>
        StockPurchaseLine.Create(purity, grams, labourRate, labourUnit);

    private static StockPurchaseDebt Debt(SettlementUnit unit, decimal amount) => new(unit, amount);

    /// <summary>
    /// Labour in milyem is has: 1.200 g at 585 + 40 is 750 g of fine gold, one debt.
    /// </summary>
    [Fact]
    public void LabourInMilyem_IsOwedInHas_OnTopOfTheMetal()
    {
        var line = Line(Karat.Karat14, 1_200m, 0.040m, SettlementUnit.PureGoldGram);

        Assert.Equal(702.000m, line.FineGrams);
        Assert.Equal(48.000m, line.LabourAmount);
        Assert.Equal([Debt(SettlementUnit.PureGoldGram, 750.00m)], StockPurchaseDebt.Of([line]));
    }

    /// <summary>
    /// Labour in dollars is owed in dollars: the same goods at 3 USD a gram leave 702 g of has
    /// <i>and</i> 3.600 USD — two debts, neither converted into the other.
    /// </summary>
    [Fact]
    public void LabourInMoney_IsOwedInThatMoney_BesideTheMetal()
    {
        var line = Line(Karat.Karat14, 1_200m, 3m, SettlementUnit.USD);

        Assert.Equal(702.000m, line.FineGrams);
        Assert.Equal(3_600.00m, line.LabourAmount);
        Assert.Equal(
            [Debt(SettlementUnit.PureGoldGram, 702.00m), Debt(SettlementUnit.USD, 3_600.00m)],
            StockPurchaseDebt.Of([line])
        );
    }

    /// <summary>
    /// The 18 ayar row of the wholesaler's own stock book: 16.005,57 g is 12.004,18 g of has. The line
    /// keeps the milligram; the account is debited to the centigram, which is what his book prints.
    /// </summary>
    [Fact]
    public void TheMetal_IsGramsTimesTheHallmark_DebitedAtTheLedgersTwoDecimals()
    {
        var line = Line(Karat.Karat18, 16_005.57m, 0m, SettlementUnit.USD);

        Assert.Equal(12_004.178m, line.FineGrams);
        Assert.Equal([Debt(SettlementUnit.PureGoldGram, 12_004.18m)], StockPurchaseDebt.Of([line]));
    }

    /// <summary>
    /// Five workshops, five rates: every line's metal and every milyem labour are one has figure, and
    /// each money is its own. Nothing is netted across units — the ledger never does.
    /// </summary>
    [Fact]
    public void ManyLines_FoldToOneHasFigure_AndOnePerCurrency()
    {
        StockPurchaseLine[] lines =
        [
            Line(Karat.Karat14, 1_000m, 0.040m, SettlementUnit.PureGoldGram), // 585 + 40
            Line(Karat.Karat14, 500m, 0.010m, SettlementUnit.PureGoldGram), // 292,5 + 5
            Line(Karat.Karat18, 200m, 3m, SettlementUnit.USD), // 150 has, 600 USD
            Line(Karat.Karat22, 100m, 5m, SettlementUnit.USD), // 91,6 has, 500 USD
            Line(Karat.Karat22, 50m, 120m, SettlementUnit.TRY), // 45,8 has, 6.000 TL
        ];

        Assert.Equal(
            [
                Debt(SettlementUnit.TRY, 6_000.00m),
                Debt(SettlementUnit.USD, 1_100.00m),
                Debt(SettlementUnit.PureGoldGram, 1_209.90m),
            ],
            StockPurchaseDebt.Of(lines).OrderBy(debt => debt.Unit)
        );
    }

    /// <summary>
    /// Goods bought without labour owe their metal and nothing else — not a labour debt of zero, which
    /// a ledger entry cannot be.
    /// </summary>
    [Fact]
    public void GoodsWithoutLabour_OweTheirMetalAlone()
    {
        var debts = StockPurchaseDebt.Of([Line(Karat.Karat22, 100m, 0m, SettlementUnit.USD)]);

        Assert.Equal([Debt(SettlementUnit.PureGoldGram, 91.60m)], debts);
    }

    /// <summary>
    /// A line is gold by hallmark, with labour in milyem or in a money the shop prices in. Fine silver
    /// and sterling are refused: the first is the wrong metal, and nothing here quotes the second.
    /// </summary>
    [Fact]
    public void ALine_RefusesWhatAPurchaseCannotOwe()
    {
        Assert.Throws<ArgumentException>(() => Line(Karat.Silver925, 100m, 0m, SettlementUnit.TRY));
        Assert.Throws<ArgumentException>(() => Line(Karat.Karat14, 100m, 0.040m, SettlementUnit.PureSilverGram));
        Assert.Throws<ArgumentException>(() => Line(Karat.Karat14, 100m, 3m, SettlementUnit.GBP));
        Assert.Throws<ArgumentOutOfRangeException>(() => Line(Karat.Karat14, 0m, 3m, SettlementUnit.USD));
        Assert.Throws<ArgumentOutOfRangeException>(() => Line(Karat.Karat14, 100m, -1m, SettlementUnit.USD));

        // Milyem is a fraction below one. 40 typed where 0,040 was meant is forty grams of has a gram.
        Assert.Throws<ArgumentOutOfRangeException>(() => Line(Karat.Karat14, 100m, 40m, SettlementUnit.PureGoldGram));
    }

    /// <summary>Each line fills the drawer as unbarcoded jewellery at its own hallmark.</summary>
    [Fact]
    public void ALine_LandsInTheDrawer_AsUnbarcodedJewelleryAtItsHallmark()
    {
        Assert.Equal(
            ValuableRef.GoldJewelry(Karat.Karat18),
            Line(Karat.Karat18, 250m, 3m, SettlementUnit.USD).Asset
        );
    }
}
