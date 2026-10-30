using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Valuables.GetCounterRate;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// The rate the counter previews and asks about is the rate the fiş is sealed at: the market's.
/// </summary>
/// <remarks>
/// No database, and that is the point: the handler is handed the market's reading and nothing that
/// could reach the tenant's own has fiyatı. That figure counts what the tenant holds —
/// <see cref="ValuerTests"/> pins where it stops.
/// </remarks>
public class CounterRateTests
{
    private const decimal FeedHasAltin = 7_050m;
    private const decimal LastKnownHasAltin = 6_990m;
    private static readonly DateTimeOffset LastKnownAt = new(2026, 9, 22, 17, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task TheCounterReadsTheMarket()
    {
        var rate = await AskAsync(feed: FeedHasAltin);

        Assert.Equal(FeedHasAltin, rate.GramRate);
        Assert.Equal(PureGoldRateSource.Feed, rate.Source);
        Assert.Null(rate.LastKnown);
    }

    /// <summary>Only when the feed is silent is the counter asked, with the last reading as its hint.</summary>
    [Fact]
    public async Task WhenTheFeedIsSilent_TheCounterTypes_WithTheLastReadingBesideIt()
    {
        var rate = await AskAsync(feed: null);

        Assert.Null(rate.GramRate);
        Assert.Null(rate.Source);
        Assert.Equal(LastKnownHasAltin, rate.LastKnown);
        Assert.Equal(LastKnownAt, rate.LastKnownAsOf);
    }

    private static async Task<CounterRateDto> AskAsync(decimal? feed)
    {
        var exchangeRates = new StubExchangeRateService(feed, lastKnown: LastKnownHasAltin, asOf: LastKnownAt);

        var result = await new GetCounterRateQueryHandler(new FineGramRates(exchangeRates), exchangeRates).Handle(
            new GetCounterRateQuery(FineMetal.Gold, DisplayCurrency.TRY),
            CancellationToken.None
        );

        return result.Value;
    }
}
