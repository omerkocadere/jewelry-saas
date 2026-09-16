using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// The board a request's whole has arithmetic is measured against: this shop's figures, the day's two
/// metal rates, and one reading for the lot.
/// </summary>
/// <remarks>
/// <para>Against a real server because the shop's figures are rows: what the board carries is what the
/// query returned, and the fallbacks only mean anything against a table that really does lack the
/// row.</para>
///
/// <para>The feed is stubbed with gold silent and silver quoting, which is the awkward combination
/// worth pinning — it is the one where a typed has altın rate has to stand while the silver side
/// still comes off the market.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class ValuerTests(SqlServerFixture fixture)
{
    private const int Us = 1;

    /// <summary>A hallmark of this class's own, so the other SQL classes' seeds cannot collide.</summary>
    private const Karat Configured = Karat.Karat21;

    /// <summary>One this shop has never set a row for — the hallmark is the only answer.</summary>
    private const Karat Unconfigured = Karat.Karat8;

    private const decimal OurPureFineness = 0.8600m;
    private const decimal OurCeyrekHas = 1.600m;

    private const decimal TypedHasAltin = 7_000m;
    private const decimal HasGumusTry = 60m;

    [RequiresDockerFact]
    public async Task TheBoardCarriesTheShopsOwnFigures()
    {
        var coin = await SeedAsync();
        var board = await BoardAsync(coin);

        Assert.Equal(OurPureFineness, board.ScrapFinenessOf(Configured));
        Assert.Equal(OurCeyrekHas, board.CoinPureGoldOf(coin.Id));
    }

    /// <summary>
    /// A shop that has set nothing trades at exactly what the metal is and what the market says a
    /// çeyrek is: it earns nothing, and it never accidentally trades at a loss.
    /// </summary>
    [RequiresDockerFact]
    public async Task WhatTheShopHasNotSet_FallsBackToTheHallmarkAndTheCatalog()
    {
        var coin = await SeedAsync();
        var uncounted = new GoldCoin { Id = coin.Id + 1000, Code = "ATA_YENI", PureGoldGrams = 6.610m };

        var board = await BoardAsync(coin, alsoInCatalog: uncounted);

        Assert.Equal(Unconfigured.GetFineness(), board.ScrapFinenessOf(Unconfigured));
        Assert.Equal(uncounted.PureGoldGrams, board.CoinPureGoldOf(uncounted.Id));
    }

    /// <summary>A coin no catalog carries is unvalued, never zero — see <c>ValuationBoard</c>.</summary>
    [RequiresDockerFact]
    public async Task ACoinTheCatalogDoesNotCarry_HasNoHasFigureAtAll()
    {
        var coin = await SeedAsync();

        Assert.Null((await BoardAsync(coin)).CoinPureGoldOf(-1));
    }

    /// <summary>
    /// Gold goes through <see cref="PureGoldRates"/> so a figure the counter typed while the feed was
    /// silent reaches the board; silver comes straight off the feed, because nothing can type one.
    /// </summary>
    [RequiresDockerFact]
    public async Task ATypedHasAltinRateStands_WhileSilverComesOffTheFeed()
    {
        var coin = await SeedAsync();
        var board = await BoardAsync(coin);

        var gold = board.RateFor(FineMetal.Gold, DisplayCurrency.TRY);
        Assert.Equal(TypedHasAltin, gold!.Price);
        Assert.Equal(PureGoldRateSource.Entered, gold.Source);
        Assert.Null(gold.AsOf);

        var silver = board.RateFor(FineMetal.Silver, DisplayCurrency.TRY);
        Assert.Equal(HasGumusTry, silver!.Price);
        Assert.Equal(PureGoldRateSource.Feed, silver.Source);
        Assert.Equal(StubExchangeRateService.QuotedAt, silver.AsOf);
    }

    /// <summary>
    /// The board is the request's snapshot, so the second ask is the same object — not a second query
    /// and, more to the point, not a second reading of the rate.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheBoardIsBuiltOnce_AndHandedBackAfterwards()
    {
        var coin = await SeedAsync();

        var user = FakeCurrentUser.OnTenant(Us);
        await using var db = fixture.CreateContext(user);
        var valuer = ValuerOn(db, user, StubGoldCoinCatalog.Holding(coin));

        Assert.Same(
            await valuer.BoardAsync(CancellationToken.None),
            await valuer.BoardAsync(CancellationToken.None)
        );
    }

    /// <summary>
    /// <b>Declare before you ask for a board.</b> Building it resolves the has altın rate for every
    /// currency, which settles them for the unit of work — a rate typed afterwards could not reach
    /// anything sealed with it, so it is refused rather than quietly dropped.
    /// </summary>
    [RequiresDockerFact]
    public async Task ARateTypedAfterTheBoardWasBuilt_IsRefused()
    {
        var coin = await SeedAsync();

        var user = FakeCurrentUser.OnTenant(Us);
        await using var db = fixture.CreateContext(user);

        var feed = new StubExchangeRateService(gramRate: null, silverGramRate: HasGumusTry);
        var rates = new PureGoldRates(feed);
        var valuer = new Valuer(new TenantRateSheet(db, user), StubGoldCoinCatalog.Holding(coin), feed, rates);

        await valuer.BoardAsync(CancellationToken.None);

        Assert.Throws<InvalidOperationException>(() => rates.Declare(DisplayCurrency.TRY, TypedHasAltin));
    }

    /// <summary>A board for this shop, with the typed gold rate declared first — as a handler must.</summary>
    private async Task<ValuationBoard> BoardAsync(GoldCoin coin, GoldCoin? alsoInCatalog = null)
    {
        var user = FakeCurrentUser.OnTenant(Us);
        await using var db = fixture.CreateContext(user);

        var catalog = alsoInCatalog is null
            ? StubGoldCoinCatalog.Holding(coin)
            : new StubGoldCoinCatalog(new Dictionary<int, GoldCoin> { [coin.Id] = coin, [alsoInCatalog.Id] = alsoInCatalog });

        return await ValuerOn(db, user, catalog).BoardAsync(CancellationToken.None);
    }

    private static Valuer ValuerOn(IApplicationDbContext db, ICurrentUser user, StubGoldCoinCatalog catalog)
    {
        var feed = new StubExchangeRateService(gramRate: null, silverGramRate: HasGumusTry);
        var rates = new PureGoldRates(feed);

        // What the counter typed, declared before anything reads — the obligation BoardAsync names.
        rates.Declare(DisplayCurrency.TRY, TypedHasAltin);

        return new Valuer(new TenantRateSheet(db, user), catalog, feed, rates);
    }

    /// <summary>This shop's 21K milyem and its çarpan for one coin. Replaced, not added to.</summary>
    private async Task<GoldCoin> SeedAsync()
    {
        await using var db = fixture.CreateContext();

        await db
            .TenantScrapRates.IgnoreQueryFilters()
            .Where(rate => rate.Purity == Configured)
            .ExecuteDeleteAsync(CancellationToken.None);

        db.TenantScrapRates.Add(
            new TenantScrapRate
            {
                TenantId = Us,
                Purity = Configured,
                BuyFineness = 0.8500m,
                SellFineness = Configured.GetFineness(),
                PureFineness = OurPureFineness,
            }
        );

        // A coin row of its own each time, so the unique (TenantId, GoldCoinId) index cannot collide
        // across the tests in this class. The catalog figure is the market's 1.605; the shop counts
        // this piece at 1.600.
        var coin = new GoldCoin
        {
            // Short enough for the Code column, unique enough that the tests in this class never
            // collide on the (TenantId, GoldCoinId) index.
            Code = $"CEYREK_{Guid.NewGuid():N}"[..20],
            GramWeight = 1.7540m,
            Fineness = 0.916m,
            PureGoldGrams = 1.605m,
            DisplayOrder = 1,
        };

        db.GoldCoins.Add(coin);
        await db.SaveChangesAsync(CancellationToken.None);

        db.TenantCoinRates.Add(
            new TenantCoinRate
            {
                TenantId = Us,
                GoldCoinId = coin.Id,
                PureGoldGrams = OurCeyrekHas,
                BuyPureGoldGrams = 1.585m,
                SellPureGoldGrams = 1.625m,
            }
        );

        await db.SaveChangesAsync(CancellationToken.None);

        return coin;
    }
}
