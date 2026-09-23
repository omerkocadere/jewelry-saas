using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Valuables.GetCounterRate;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// The rate the counter previews and asks about is the rate the fiş is sealed at.
/// </summary>
/// <remarks>
/// Against a real server because the shop's has fiyatı is a row: the point is that the answer comes off
/// the same board <c>CompleteSaleDocumentCommand</c> seals from, shop over market, rather than off the
/// feed alone.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class CounterRateTests(SqlServerFixture fixture)
{
    private const int Us = 1;
    private const decimal FeedHasAltin = 7_050m;
    private const decimal ShopHasAltin = 6_800m;
    private const decimal LastKnownHasAltin = 6_990m;
    private static readonly DateTimeOffset LastKnownAt = new(2026, 9, 22, 17, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// With a has fiyatı set for today, the counter reads it — not the feed. Before, "kalan ≈ x has" was
    /// worked out at the feed's rate and written at the shop's.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheShopsHasFiyati_IsTheRateTheCounterReads()
    {
        await SetShopRateAsync(ShopHasAltin);

        var rate = await AskAsync(feed: FeedHasAltin);

        Assert.Equal(ShopHasAltin, rate.GramRate);
        Assert.Equal(PureGoldRateSource.Shop, rate.Source);
        Assert.Null(rate.LastKnown);
    }

    [RequiresDockerFact]
    public async Task WithNoShopFigure_TheCounterReadsTheFeed()
    {
        await SetShopRateAsync(null);

        var rate = await AskAsync(feed: FeedHasAltin);

        Assert.Equal(FeedHasAltin, rate.GramRate);
        Assert.Equal(PureGoldRateSource.Feed, rate.Source);
    }

    /// <summary>
    /// A shop figure answers a silent feed too, so the counter is not asked to type a rate the server
    /// would ignore.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheShopsHasFiyati_AnswersASilentFeed()
    {
        await SetShopRateAsync(ShopHasAltin);

        var rate = await AskAsync(feed: null);

        Assert.Equal(ShopHasAltin, rate.GramRate);
        Assert.Equal(PureGoldRateSource.Shop, rate.Source);
    }

    /// <summary>Only when nothing can answer is the counter asked, with the last reading as its hint.</summary>
    [RequiresDockerFact]
    public async Task WhenNothingAnswers_TheCounterTypes_WithTheLastReadingBesideIt()
    {
        await SetShopRateAsync(null);

        var rate = await AskAsync(feed: null);

        Assert.Null(rate.GramRate);
        Assert.Null(rate.Source);
        Assert.Equal(LastKnownHasAltin, rate.LastKnown);
        Assert.Equal(LastKnownAt, rate.LastKnownAsOf);
    }

    private async Task<CounterRateDto> AskAsync(decimal? feed)
    {
        var user = FakeCurrentUser.OnTenant(Us);
        await using var db = fixture.CreateContext(user);

        var exchangeRates = new StubExchangeRateService(feed, lastKnown: LastKnownHasAltin, asOf: LastKnownAt);
        var valuer = new Valuer(
            new TenantRateSheet(db, user, TimeProvider.System),
            new StubGoldCoinCatalog(new Dictionary<int, GoldCoin>()),
            new FineGramRates(exchangeRates)
        );

        var result = await new GetCounterRateQueryHandler(valuer, exchangeRates).Handle(
            new GetCounterRateQuery(FineMetal.Gold, DisplayCurrency.TRY),
            CancellationToken.None
        );

        return result.Value;
    }

    /// <summary>This shop's has altın fiyatı in lira for today, or none. Replaced, not added to.</summary>
    private async Task SetShopRateAsync(decimal? gramPrice)
    {
        await using var db = fixture.CreateContext();

        await db
            .TenantFineRates.IgnoreQueryFilters()
            .Where(r => r.TenantId == Us && r.Metal == FineMetal.Gold && r.Currency == DisplayCurrency.TRY)
            .ExecuteDeleteAsync(CancellationToken.None);

        if (gramPrice is { } price)
        {
            db.TenantFineRates.Add(
                new TenantFineRate
                {
                    TenantId = Us,
                    Metal = FineMetal.Gold,
                    Currency = DisplayCurrency.TRY,
                    GramPrice = price,
                    Day = TimeProvider.System.GetShopToday(),
                }
            );
        }

        await db.SaveChangesAsync(CancellationToken.None);
    }
}
