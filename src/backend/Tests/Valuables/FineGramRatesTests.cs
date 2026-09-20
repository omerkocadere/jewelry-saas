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
/// <remarks>
/// The shop's own has fiyatı is not tested here because it is not this class's to apply — it is shop
/// policy, laid over the market by <c>Valuer</c> where the shop's çarpanları are already composed. See
/// <see cref="ValuerTests"/>.
/// </remarks>
public class FineGramRatesTests
{
    private static FineGramRates Rates(decimal? feed, decimal? silverFeed = null) =>
        new(new StubExchangeRateService(feed, silverGramRate: silverFeed));

    private static Task<ResolvedFineRate?> GoldAsync(FineGramRates rates, DisplayCurrency currency) =>
        rates.ForAsync(FineMetal.Gold, currency, default);

    [Fact]
    public async Task FeedWins_EvenWhenSomebodyTyped()
    {
        var rates = Rates(feed: 7_050m);
        rates.Declare(DisplayCurrency.TRY, 7_100m);

        var resolved = await GoldAsync(rates, DisplayCurrency.TRY);

        // A typed number overruling a live feed is the door this design refuses to leave open.
        Assert.Equal(7_050m, resolved!.Value.Price);
        Assert.Equal(PureGoldRateSource.Feed, resolved.Value.Source);
    }

    [Fact]
    public async Task InTheFeedsSilence_TheTypedFigureStands()
    {
        var rates = Rates(feed: null);
        rates.Declare(DisplayCurrency.TRY, 7_100m);

        var resolved = await GoldAsync(rates, DisplayCurrency.TRY);

        Assert.Equal(7_100m, resolved!.Value.Price);
        Assert.Equal(PureGoldRateSource.Entered, resolved.Value.Source);
    }

    [Fact]
    public async Task NeitherOne_IsNoAnswerAtAll()
    {
        Assert.Null(await GoldAsync(Rates(feed: null), DisplayCurrency.TRY));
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

        Assert.Null(await GoldAsync(rates, DisplayCurrency.USD));
    }

    /// <summary>
    /// Silver reads the silver feed and nothing else — <c>GUMUS_TL</c> where gold reads
    /// <c>HAS_ALTIN</c>.
    /// </summary>
    /// <remarks>
    /// One door for both metals, because <c>GetMetalGramRateAsync</c> answers for both. Read off a
    /// second path beside this class, silver could never see a figure this class held.
    /// </remarks>
    [Fact]
    public async Task SilverReadsItsOwnFeed()
    {
        var rates = Rates(feed: 7_000m, silverFeed: 60m);

        var resolved = await rates.ForAsync(FineMetal.Silver, DisplayCurrency.TRY, default);

        Assert.Equal(60m, resolved!.Value.Price);
        Assert.Equal(PureGoldRateSource.Feed, resolved.Value.Source);
    }

    /// <summary>
    /// <b>A typed figure is a has altın figure and rescues nothing else.</b> The counter has no field
    /// for a has gümüş rate, so a silver fiş rung up in a silent feed reports no profit rather than one
    /// valued at the gold rate — which would report the shop's silver margin as gold it never owned.
    /// </summary>
    [Fact]
    public async Task ATypedGoldFigure_DoesNotStandInForSilver()
    {
        var rates = Rates(feed: null, silverFeed: null);
        rates.Declare(DisplayCurrency.TRY, 7_100m);

        Assert.Null(await rates.ForAsync(FineMetal.Silver, DisplayCurrency.TRY, default));
    }

    /// <summary>
    /// A rate the counter can read has to say how old it is; one a person typed has no such moment,
    /// and the row already carries who typed it.
    /// </summary>
    [Fact]
    public async Task AFedRateCarriesItsMoment_ATypedOneDoesNot()
    {
        var fed = await GoldAsync(Rates(feed: 7_050m), DisplayCurrency.TRY);
        Assert.Equal(StubExchangeRateService.QuotedAt, fed!.Value.AsOf);

        var typed = Rates(feed: null);
        typed.Declare(DisplayCurrency.TRY, 7_100m);

        Assert.Null((await GoldAsync(typed, DisplayCurrency.TRY))!.Value.AsOf);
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
        await GoldAsync(rates, DisplayCurrency.TRY);

        Assert.Throws<InvalidOperationException>(() => rates.Declare(DisplayCurrency.TRY, 7_100m));
    }

    /// <summary>
    /// Reading the silver side leaves the gold declaration open: the guard is per pair, and a
    /// declaration is a has altın fact.
    /// </summary>
    [Fact]
    public async Task ReadingSilver_DoesNotCloseTheGoldDeclaration()
    {
        var rates = Rates(feed: null);
        await rates.ForAsync(FineMetal.Silver, DisplayCurrency.TRY, default);

        rates.Declare(DisplayCurrency.TRY, 7_100m);

        Assert.Equal(7_100m, (await GoldAsync(rates, DisplayCurrency.TRY))!.Value.Price);
    }

    [Fact]
    public async Task ACurrencyNobodyHasReadYet_CanStillBeDeclared()
    {
        var rates = Rates(feed: null);
        await GoldAsync(rates, DisplayCurrency.TRY);

        rates.Declare(DisplayCurrency.USD, 205m);

        Assert.Equal(205m, (await GoldAsync(rates, DisplayCurrency.USD))!.Value.Price);
    }

    [Fact]
    public async Task TheFeedIsAskedOncePerPair()
    {
        var stub = new CountingExchangeRateService(7_000m);
        var rates = new FineGramRates(stub);

        await GoldAsync(rates, DisplayCurrency.TRY);
        await GoldAsync(rates, DisplayCurrency.TRY);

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
