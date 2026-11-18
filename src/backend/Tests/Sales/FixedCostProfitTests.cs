using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// The one line that is not measured in has: a watch bought for 100 € and sold for 200 € made 100 €.
/// </summary>
/// <remarks>
/// <b>The answer is in the cost's currency, whatever the customer settled in.</b> The cost is the
/// fact the tenant is sure of — it paid it, in that money — and it is snapshotted on the line. Stating
/// the profit in the document's currency instead would restate what the piece earned every time a
/// cross-rate moved.
/// </remarks>
public class FixedCostProfitTests
{
    /// <summary>The counter's euro that day: 1 € = 45 ₺, so a lira buys 1/45 of one.</summary>
    private static readonly IReadOnlyDictionary<DisplayCurrency, decimal?> IntoEuro = new Dictionary<
        DisplayCurrency,
        decimal?
    >
    {
        [DisplayCurrency.TRY] = 1m / 45m,
        [DisplayCurrency.EUR] = 1m,
    };

    [Fact]
    public void SoldInItsOwnCurrency_TheProfitIsThePlainDifference()
    {
        var profit = FixedCostProfit.Of(200m, DisplayCurrency.EUR, 100m, DisplayCurrency.EUR, IntoEuro);

        Assert.Equal(100.00m, profit);
    }

    [Fact]
    public void SoldInLira_TheLineCrossesIntoTheCostsCurrency()
    {
        // 9.000 ₺ at 45 ₺/€ is 200 €, less the 100 € it cost.
        var profit = FixedCostProfit.Of(9_000m, DisplayCurrency.TRY, 100m, DisplayCurrency.EUR, IntoEuro);

        Assert.Equal(100.00m, profit);
    }

    [Fact]
    public void WithNoCrossRate_TheLineEarnsNoFigureAtAll()
    {
        // Not zero, and not the lira difference: an outage leaves the fiş uncomputed rather than
        // reporting a watch as having broken even.
        var noEuro = new Dictionary<DisplayCurrency, decimal?> { [DisplayCurrency.TRY] = null };

        Assert.Null(FixedCostProfit.Of(9_000m, DisplayCurrency.TRY, 100m, DisplayCurrency.EUR, noEuro));
    }

    [Fact]
    public void SelfConversion_NeedsNoRate()
    {
        // A euro is a euro whether or not the feed had anything to say that minute. Reading it out of
        // the dictionary would make the commonest case fail during an outage.
        var nothing = new Dictionary<DisplayCurrency, decimal?>();

        Assert.Equal(100.00m, FixedCostProfit.Of(200m, DisplayCurrency.EUR, 100m, DisplayCurrency.EUR, nothing));
    }

    [Fact]
    public void ALineSoldUnderItsCost_ReportsTheLoss()
    {
        Assert.Equal(-25.00m, FixedCostProfit.Of(75m, DisplayCurrency.EUR, 100m, DisplayCurrency.EUR, IntoEuro));
    }

    [Fact]
    public void TheConvertedSale_LandsOnTheMinorUnit()
    {
        // 1.000 ₺ ÷ 45 = 22,2222… €, which the line prints as 22,22 before the cost comes off it.
        Assert.Equal(12.22m, FixedCostProfit.Of(1_000m, DisplayCurrency.TRY, 10m, DisplayCurrency.EUR, IntoEuro));
    }

    [Fact]
    public void ANonPositiveFactor_IsNoRateAtAll()
    {
        var zeroed = new Dictionary<DisplayCurrency, decimal?> { [DisplayCurrency.TRY] = 0m };

        Assert.Null(FixedCostProfit.Of(9_000m, DisplayCurrency.TRY, 100m, DisplayCurrency.EUR, zeroed));
    }
}
