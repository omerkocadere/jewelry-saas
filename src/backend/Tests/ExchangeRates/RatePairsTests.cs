using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Tests.ExchangeRates;

/// <summary>
/// Pins which instrument answers a pricing question.
/// </summary>
/// <remarks>
/// This table existed twice, character-for-character, in the rate service and the status handler.
/// Copies of a mapping like this do not stay equal, and the failure is silent: whichever copy a later
/// change misses starts quoting a different instrument, and both readings look like prices.
/// </remarks>
public class RatePairsTests
{
    [Theory]
    [InlineData(MetalType.Gold, DisplayCurrency.TRY, CurrencyCode.HAS_ALTIN)]
    [InlineData(MetalType.Gold, DisplayCurrency.USD, CurrencyCode.HAS_USD)]
    [InlineData(MetalType.Gold, DisplayCurrency.EUR, CurrencyCode.HAS_EUR)]
    [InlineData(MetalType.Silver, DisplayCurrency.TRY, CurrencyCode.GUMUS_TL)]
    [InlineData(MetalType.Silver, DisplayCurrency.USD, CurrencyCode.XAG_USD)]
    [InlineData(MetalType.Silver, DisplayCurrency.EUR, CurrencyCode.XAG_EUR)]
    public void Every_metal_and_currency_resolves(MetalType metal, DisplayCurrency currency, CurrencyCode expected) =>
        Assert.Equal(expected, RatePairs.ForMetal(metal, currency));

    [Fact]
    public void Gold_resolves_to_has_never_to_a_bar()
    {
        // Has is the metal scrap is valued against; a gram bar is a manufactured product with its own
        // wider market. Measured on the live feed the bar's bid sits below has and its ask above —
        // pricing a bar off has cost the tenant on both sides of the trade.
        foreach (var currency in Enum.GetValues<DisplayCurrency>())
        {
            var code = RatePairs.ForMetal(MetalType.Gold, currency);

            Assert.DoesNotContain("GRAM", code.ToString(), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(DisplayCurrency.USD, DisplayCurrency.TRY, CurrencyCode.USD_TRY, false)]
    [InlineData(DisplayCurrency.TRY, DisplayCurrency.USD, CurrencyCode.USD_TRY, true)]
    [InlineData(DisplayCurrency.EUR, DisplayCurrency.TRY, CurrencyCode.EUR_TRY, false)]
    [InlineData(DisplayCurrency.TRY, DisplayCurrency.EUR, CurrencyCode.EUR_TRY, true)]
    [InlineData(DisplayCurrency.EUR, DisplayCurrency.USD, CurrencyCode.EUR_USD, false)]
    [InlineData(DisplayCurrency.USD, DisplayCurrency.EUR, CurrencyCode.EUR_USD, true)]
    public void Every_cross_pair_resolves_with_its_direction(
        DisplayCurrency from,
        DisplayCurrency to,
        CurrencyCode expectedCode,
        bool expectedInvert
    ) => Assert.Equal((expectedCode, expectedInvert), RatePairs.ForCross(from, to));

    [Fact]
    public void Both_directions_of_a_pair_read_the_same_stored_row()
    {
        // Pairs are stored one way round only. Storing the reciprocal too would be two numbers free
        // to drift apart, so the second direction is served by inverting the first.
        var (forward, forwardInverts) = RatePairs.ForCross(DisplayCurrency.USD, DisplayCurrency.TRY);
        var (back, backInverts) = RatePairs.ForCross(DisplayCurrency.TRY, DisplayCurrency.USD);

        Assert.Equal(forward, back);
        Assert.NotEqual(forwardInverts, backInverts);
    }
}
