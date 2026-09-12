using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// <b>While the feed can speak it is the only authority.</b> A typed figure stands only in its
/// silence, and when it does it is stamped as such.
/// </summary>
public class PureGoldRatesTests
{
    private static PureGoldRates Rates(decimal? feed) => new(new StubExchangeRateService(feed));

    [Fact]
    public async Task FeedWins_EvenWhenSomebodyTyped()
    {
        var rates = Rates(feed: 7_050m);
        rates.Declare(DisplayCurrency.TRY, 7_100m);

        var resolved = await rates.ForAsync(DisplayCurrency.TRY, default);

        // A typed number overruling a live feed is the door this design refuses to leave open.
        Assert.Equal(7_050m, resolved!.Value.Price);
        Assert.Equal(PureGoldRateSource.Feed, resolved.Value.Source);
    }

    [Fact]
    public async Task InTheFeedsSilence_TheTypedFigureStands()
    {
        var rates = Rates(feed: null);
        rates.Declare(DisplayCurrency.TRY, 7_100m);

        var resolved = await rates.ForAsync(DisplayCurrency.TRY, default);

        Assert.Equal(7_100m, resolved!.Value.Price);
        Assert.Equal(PureGoldRateSource.Entered, resolved.Value.Source);
    }

    [Fact]
    public async Task NeitherOne_IsNoAnswerAtAll()
    {
        var resolved = await Rates(feed: null).ForAsync(DisplayCurrency.TRY, default);

        Assert.Null(resolved);
    }

    /// <summary>
    /// A rate is a fact about one currency: a dollar tender inside a ₺ fiş wants the dollar's own has
    /// rate. A figure typed for lira does not rescue the dollar line.
    /// </summary>
    [Fact]
    public async Task ADeclarationBelongsToOneCurrency()
    {
        var rates = Rates(feed: null);
        rates.Declare(DisplayCurrency.TRY, 7_100m);

        Assert.Null(await rates.ForAsync(DisplayCurrency.USD, default));
    }

    [Fact]
    public async Task TheFeedIsAskedOncePerCurrency()
    {
        var stub = new CountingExchangeRateService(7_000m);
        var rates = new PureGoldRates(stub);

        await rates.ForAsync(DisplayCurrency.TRY, default);
        await rates.ForAsync(DisplayCurrency.TRY, default);

        // A fiş carries ten lines in the same currency; it should not make ten round trips.
        Assert.Equal(1, stub.Calls);
    }

    private sealed class CountingExchangeRateService(decimal? gramRate) : StubExchangeRateService(gramRate)
    {
        public int Calls { get; private set; }

        public override Task<MetalRate?> GetMetalGramRateAsync(
            SettlementUnit metalUnit,
            DisplayCurrency currency,
            CancellationToken cancellationToken = default
        )
        {
            Calls++;
            return base.GetMetalGramRateAsync(metalUnit, currency, cancellationToken);
        }
    }
}
