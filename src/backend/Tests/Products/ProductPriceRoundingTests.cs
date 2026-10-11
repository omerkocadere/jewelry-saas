using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Tests.Products;

/// <summary>
/// The label a piece is printed with is its price rounded to the kuruş — by the module's one rule.
/// </summary>
/// <remarks>
/// Every other money figure rounds away from zero through <c>ValuationMath.RoundMoney</c>. A label that
/// rounded half to even printed a kuruş the counter never charged, and the sale policy then judged the
/// price against a cost the label had silently dropped a kuruş from.
/// </remarks>
public class ProductPriceRoundingTests
{
    private static readonly DateTimeOffset AsOf = new(2026, 10, 3, 10, 8, 0, TimeSpan.Zero);

    /// <summary>
    /// A 14K piece of 1,00 g with 0,415 of işçilik — exactly 1,000 has — at a has rate of
    /// <paramref name="gramRate"/>, so its cost is that rate to the last decimal.
    /// </summary>
    private static decimal? PriceAt(decimal? gramRate, decimal profitMargin = 0m) =>
        ProductEnrichment.CalculatePrice(GoldPiece(), profitMargin, Rates(gold: gramRate)).Price;

    private static ProductSummaryDto GoldPiece() =>
        new()
        {
            PricingMode = PricingMode.GramBased,
            MetalType = MetalType.Gold,
            Purity = Karat.Karat14,
            NetWeight = 1.00m,
            Workmanship = 0.415m,
        };

    /// <summary>The day's rates: a has rate for gold, or none — a feed that is out.</summary>
    private static PriceCalculationContext Rates(
        decimal? gold,
        Dictionary<DisplayCurrency, decimal?>? conversions = null
    ) =>
        new(
            new MetalRatesResult(gold is { } rate ? new MetalRate(rate, Provider.Harem, AsOf) : null, null),
            DisplayCurrency.TRY,
            conversions ?? new Dictionary<DisplayCurrency, decimal?>()
        );

    [Fact]
    public void AHalfKurus_RoundsUp_NotToEven()
    {
        // 100,005 sits exactly on a half kuruş. Round-half-to-even prints 100,00; the module's rule 100,01.
        Assert.Equal(100.01m, PriceAt(100.005m));
        Assert.Equal(100.02m, PriceAt(100.015m));
    }

    [Fact]
    public void ALabelCarriesTheMarginAndIsRoundedOnce()
    {
        // 16.301,3624 at no margin is 16.301,36; the same cost with 10% on it is 17.931,49864 → 17.931,50.
        Assert.Equal(16_301.36m, PriceAt(16_301.3624m));
        Assert.Equal(17_931.50m, PriceAt(16_301.3624m, profitMargin: 10m));
    }

    // ── A piece nothing prices ───────────────────────────────────────────────────────────────────────────────────
    //
    // It used to be answered as a price of 0, and the till had to know that this zero was not one.

    [Fact]
    public void AGoldPiece_WithNoHasRateInForce_HasNoPrice_NotAPriceOfZero()
    {
        // The feed is out. Whatever the margin: there is no cost to put it on.
        Assert.Null(PriceAt(gramRate: null));
        Assert.Null(PriceAt(gramRate: null, profitMargin: 25m));
    }

    [Fact]
    public void ASilverPiece_IsNotPricedOffTheGoldRate()
    {
        var silver = GoldPiece();
        silver.MetalType = MetalType.Silver;
        silver.Purity = Karat.Silver925;

        // Gold is quoted, silver is not: the piece has no price, rather than gold's.
        Assert.Null(ProductEnrichment.CalculatePrice(silver, 0m, Rates(gold: 7_000m)).Price);
    }

    [Fact]
    public void AFixedCostPiece_IsPricedWhereItsCurrencyConverts_AndHasNoPriceWhereItDoesNot()
    {
        var watch = new ProductSummaryDto
        {
            PricingMode = PricingMode.FixedCost,
            FixedCost = 1_000m,
            FixedCostCurrency = DisplayCurrency.USD,
        };

        // $1.000 at 40 lira to the dollar, with 10% on it.
        var quoted = Rates(gold: null, new Dictionary<DisplayCurrency, decimal?> { [DisplayCurrency.USD] = 40m });
        Assert.Equal(44_000m, ProductEnrichment.CalculatePrice(watch, 10m, quoted).Price);

        // No dollar rate today — and a rate that is there but empty, which is the same thing.
        Assert.Null(ProductEnrichment.CalculatePrice(watch, 10m, Rates(gold: 7_000m)).Price);
        var unquoted = Rates(gold: 7_000m, new Dictionary<DisplayCurrency, decimal?> { [DisplayCurrency.USD] = null });
        Assert.Null(ProductEnrichment.CalculatePrice(watch, 10m, unquoted).Price);
    }

    [Fact]
    public void APieceThatCostsNothing_IsPricedAtZero_WhichIsNotTheSameAsUnpriced()
    {
        // Zero is a price — the one the old answer could not tell from "no price".
        var gift = new ProductSummaryDto
        {
            PricingMode = PricingMode.FixedCost,
            FixedCost = 0m,
            FixedCostCurrency = DisplayCurrency.TRY,
        };
        var lira = Rates(gold: null, new Dictionary<DisplayCurrency, decimal?> { [DisplayCurrency.TRY] = 1m });

        Assert.Equal(0m, ProductEnrichment.CalculatePrice(gift, 10m, lira).Price);
    }

    [Fact]
    public void TheCurrencyIsSaid_WhetherOrNotThereIsAPrice() =>
        Assert.Equal(
            DisplayCurrency.TRY,
            ProductEnrichment.CalculatePrice(GoldPiece(), 0m, Rates(gold: null)).Currency
        );
}
