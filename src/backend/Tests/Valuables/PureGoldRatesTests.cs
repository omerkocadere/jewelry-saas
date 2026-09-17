using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Valuables;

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

    /// <summary>
    /// A rate the counter can read has to say how old it is; one a person typed has no such moment,
    /// and the row already carries who typed it.
    /// </summary>
    [Fact]
    public async Task AFedRateCarriesItsMoment_ATypedOneDoesNot()
    {
        var fed = await Rates(feed: 7_050m).ForAsync(DisplayCurrency.TRY, default);
        Assert.Equal(StubExchangeRateService.QuotedAt, fed!.Value.AsOf);

        var typed = Rates(feed: null);
        typed.Declare(DisplayCurrency.TRY, 7_100m);

        Assert.Null((await typed.ForAsync(DisplayCurrency.TRY, default))!.Value.AsOf);
    }

    /// <summary>
    /// <b>Declare everything before reading anything.</b> The first read settles that currency for
    /// the whole unit of work, so a declaration arriving afterwards cannot change what was already
    /// valued with it.
    /// </summary>
    /// <remarks>
    /// Loud rather than harmless, because the shape that produced it was invisible: a handler
    /// declaring inside a retried transaction lambda declared a second time on the second attempt,
    /// believing its typed rate was in force over figures already worked out without it.
    /// </remarks>
    [Fact]
    public async Task ADeclarationAfterTheCurrencyWasRead_IsRefused()
    {
        var rates = Rates(feed: null);
        await rates.ForAsync(DisplayCurrency.TRY, default);

        Assert.Throws<InvalidOperationException>(() => rates.Declare(DisplayCurrency.TRY, 7_100m));
    }

    [Fact]
    public async Task ACurrencyNobodyHasReadYet_CanStillBeDeclared()
    {
        var rates = Rates(feed: null);
        await rates.ForAsync(DisplayCurrency.TRY, default);

        rates.Declare(DisplayCurrency.USD, 205m);

        Assert.Equal(205m, (await rates.ForAsync(DisplayCurrency.USD, default))!.Value.Price);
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
