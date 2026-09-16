using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// Plain fiş lines for tests whose question is the document's money, not what its legs are worth.
/// </summary>
/// <remarks>
/// <c>SaleDocument.Complete</c> folds its totals from the lines it is given, so a test that wants a
/// fiş of ₺100.000 against ₺80.000 has to hand it lines that add up to that. These are the shortest
/// honest ones.
/// </remarks>
internal static class FisLines
{
    /// <summary>A register that measures nothing in has, on an empty board.</summary>
    public static readonly FineSettlement NoHas = new(
        null,
        new ValuationBoard
        {
            GoldRates = new Dictionary<DisplayCurrency, FineRate>(),
            SilverRates = new Dictionary<DisplayCurrency, FineRate>(),
            ScrapPureFineness = new Dictionary<Karat, decimal>(),
            CoinPureGold = new Dictionary<int, decimal>(),
        }
    );

    /// <summary>Lira handed over the counter.</summary>
    public static SaleDocumentItem Given(decimal amount) =>
        SaleDocumentItem.ForValuable(
            ValuableRef.Cash(SettlementUnit.TRY),
            LinePricing.Of(PriceBasis.PerUnit, amount, 1m),
            pureGoldGrams: 0m,
            LegValuation.Unvalued
        );

    /// <summary>Lira taken in — or, with <paramref name="pureGoldGrams"/>, 22K hurda settled for that much.</summary>
    public static SaleDocumentTender Taken(decimal amount, decimal pureGoldGrams = 0m) =>
        pureGoldGrams == 0m
            ? SaleDocumentTender.Take(
                TenderKind.Cash,
                ValuableRef.Cash(SettlementUnit.TRY),
                LinePricing.Of(PriceBasis.PerUnit, amount, 1m),
                0m,
                NoHas
            )
            : SaleDocumentTender.Take(
                TenderKind.ScrapGold,
                ValuableRef.ScrapGold(Karat.Karat22),
                LinePricing.Of(PriceBasis.Lot, pureGoldGrams, amount),
                pureGoldGrams,
                NoHas
            );
}
