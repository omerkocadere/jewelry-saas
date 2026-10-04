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
    private static decimal PriceAt(decimal gramRate, decimal profitMargin = 0m)
    {
        var piece = new ProductSummaryDto
        {
            PricingMode = PricingMode.GramBased,
            MetalType = MetalType.Gold,
            Purity = Karat.Karat14,
            NetWeight = 1.00m,
            Workmanship = 0.415m,
        };
        var ctx = new PriceCalculationContext(
            new MetalRatesResult(new MetalRate(gramRate, Provider.Harem, AsOf), null),
            DisplayCurrency.TRY,
            new Dictionary<DisplayCurrency, decimal?>()
        );

        return ProductEnrichment.CalculatePrice(piece, profitMargin, ctx).Price;
    }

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
}
