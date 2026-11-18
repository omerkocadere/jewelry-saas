using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// The board a request's whole has arithmetic is measured against: this tenant's figures, the day's two
/// metal rates, and one reading for the lot.
/// </summary>
/// <remarks>
/// <para>Against a real server because the tenant's figures are rows: what the board carries is what the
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

    /// <summary>One this tenant has never set a row for — the hallmark is the only answer.</summary>
    private const Karat Unconfigured = Karat.Karat8;

    private const decimal OurPureFineness = 0.8600m;
    private const decimal OurCeyrekHas = 1.600m;

    private const decimal TypedHasAltin = 7_000m;
    private const decimal HasGumusTry = 60m;

    [RequiresDockerFact]
    public async Task TheBoardCarriesTheTenantsOwnFigures()
    {
        var coin = await SeedAsync();
        var board = await BoardAsync(coin);

        Assert.Equal(OurPureFineness, board.FineGramsPerUnitOf(ValuableRef.Gold(Configured)));
        Assert.Equal(OurCeyrekHas, board.FineGramsPerUnitOf(ValuableRef.Coin(coin.Id)));
    }

    /// <summary>
    /// A tenant that has set nothing trades at exactly what the metal is and what the market says a
    /// çeyrek is: it earns nothing, and it never accidentally trades at a loss.
    /// </summary>
    [RequiresDockerFact]
    public async Task WhatTheTenantHasNotSet_FallsBackToTheHallmarkAndTheCatalog()
    {
        var coin = await SeedAsync();
        var uncounted = new GoldCoin
        {
            Id = coin.Id + 1000,
            Code = "ATA_YENI",
            PureGoldGrams = 6.610m,
        };

        var board = await BoardAsync(coin, alsoInCatalog: uncounted);

        Assert.Equal(Unconfigured.GetFineness(), board.FineGramsPerUnitOf(ValuableRef.Gold(Unconfigured)));
        Assert.Equal(uncounted.PureGoldGrams, board.FineGramsPerUnitOf(ValuableRef.Coin(uncounted.Id)));
    }

    /// <summary>A coin no catalog carries is unvalued, never zero — see <c>ValuationBoard</c>.</summary>
    [RequiresDockerFact]
    public async Task ACoinTheCatalogDoesNotCarry_HasNoHasFigureAtAll()
    {
        var coin = await SeedAsync();

        Assert.Null((await BoardAsync(coin)).FineGramsPerUnitOf(ValuableRef.Coin(-1)));
    }

    /// <summary>
    /// The çarpan of gram altın — the 24K row — is a tenant figure like any other, and reaches the board the same way.
    /// Seeded under its 995 mark, as the settings allow: gold is never counted over its hallmark.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheBoardCarriesTheTenantsGramAltinCarpan()
    {
        var coin = await SeedAsync();
        await SeedGoldRateAsync(Karat.Karat24, 0.9900m);

        var board = await BoardAsync(coin);

        Assert.Equal(0.9900m, board.FineGramsPerUnitOf(ValuableRef.Gold(Karat.Karat24)));

        // And the hallmark still answers for the one it has not set.
        Assert.Equal(Unconfigured.GetFineness(), board.FineGramsPerUnitOf(ValuableRef.Gold(Unconfigured)));
    }

    /// <summary>
    /// <b>On the board the tenant's holdings are counted on, its own has fiyatı beats both the feed and
    /// the counter.</b> It is the owner declaring what their stock is worth today — where a figure typed
    /// on one fiş is a seller working around an outage.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheTenantsOwnHasFiyati_CountsWhatTheTenantHolds()
    {
        var coin = await SeedAsync();
        await ClearFineRatesAsync();
        await SeedFineRateAsync(FineMetal.Gold, 6_800m);
        await SeedFineRateAsync(FineMetal.Silver, 55m);

        var board = await HoldingsBoardAsync(coin);

        // Gold: the counter typed 7.000 into a silent feed, and the tenant's own figure still wins.
        var gold = board.RateFor(FineMetal.Gold, DisplayCurrency.TRY);
        Assert.Equal(6_800m, gold!.Price);
        Assert.Equal(PureGoldRateSource.Tenant, gold.Source);

        // Silver: the feed is quoting 60 and the tenant's 55 wins anyway.
        var silver = board.RateFor(FineMetal.Silver, DisplayCurrency.TRY);
        Assert.Equal(55m, silver!.Price);
        Assert.Equal(PureGoldRateSource.Tenant, silver.Source);
    }

    /// <summary>
    /// <b>And it seals no fiş.</b> The board a document is measured on carries the market's rates and
    /// nothing over them, with the very rows above in the table — while the same request's Kasa still
    /// reads the tenant's figure, and both count metal at one set of çarpanları.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheTenantsOwnHasFiyati_NeverReachesTheBoardAFisIsSealedOn()
    {
        var coin = await SeedAsync();
        await ClearFineRatesAsync();
        await SeedFineRateAsync(FineMetal.Gold, 6_800m);
        await SeedFineRateAsync(FineMetal.Silver, 55m);

        var user = FakeCurrentUser.OnTenant(Us);
        await using var db = fixture.CreateContext(user);
        var valuer = ValuerOn(db, StubGoldCoinCatalog.Holding(coin));

        var document = await valuer.DocumentBoardAsync(CancellationToken.None);
        var holdings = await valuer.HoldingsBoardAsync(CancellationToken.None);

        // The fiş: gold is the figure typed into the feed's silence, silver the feed's own.
        var gold = document.RateFor(FineMetal.Gold, DisplayCurrency.TRY);
        Assert.Equal(TypedHasAltin, gold!.Price);
        Assert.Equal(PureGoldRateSource.Entered, gold.Source);

        var silver = document.RateFor(FineMetal.Silver, DisplayCurrency.TRY);
        Assert.Equal(HasGumusTry, silver!.Price);
        Assert.Equal(PureGoldRateSource.Feed, silver.Source);

        // The Kasa, on the same request: the tenant's own.
        Assert.Equal(PureGoldRateSource.Tenant, holdings.RateFor(FineMetal.Gold, DisplayCurrency.TRY)!.Source);

        // One table of çarpanları for both, read once.
        Assert.Same(document.FineConversions, holdings.FineConversions);
    }

    /// <summary>
    /// A pair the tenant has set nothing for stays on the market — which is what makes clearing one row
    /// the whole of "go back to the feed".
    /// </summary>
    [RequiresDockerFact]
    public async Task APairTheTenantHasNotSet_StaysOnTheMarket()
    {
        var coin = await SeedAsync();
        await ClearFineRatesAsync();
        await SeedFineRateAsync(FineMetal.Gold, 6_800m);

        var silver = (await HoldingsBoardAsync(coin)).RateFor(FineMetal.Silver, DisplayCurrency.TRY);

        Assert.Equal(HasGumusTry, silver!.Price);
        Assert.Equal(PureGoldRateSource.Feed, silver.Source);
    }

    /// <summary>
    /// <b>A figure that outranks a live quote has to say how old it is.</b> That stamp is the whole
    /// answer to a tenant price going stale: it is printed beside the rate wherever the rate is printed,
    /// so nobody has to remember when they typed it.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheTenantsRateCarriesTheMomentItWasSet()
    {
        var coin = await SeedAsync();
        await ClearFineRatesAsync();
        await SeedFineRateAsync(FineMetal.Gold, 6_800m);

        var gold = (await HoldingsBoardAsync(coin)).RateFor(FineMetal.Gold, DisplayCurrency.TRY);

        await using var db = fixture.CreateContext();
        var row = await db
            .TenantFineRates.IgnoreQueryFilters()
            .SingleAsync(r => r.TenantId == Us && r.Metal == FineMetal.Gold && r.Currency == DisplayCurrency.TRY);

        Assert.Equal(row.LastModified ?? row.Created, gold!.AsOf);
        Assert.NotNull(gold.AsOf);
    }

    /// <summary>
    /// On the board a fiş is sealed on, gold goes through <see cref="FineGramRates"/> so a figure the
    /// counter typed while the feed was silent reaches it; silver comes straight off the feed, because
    /// nothing types a silver rate.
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
    /// A board is the request's snapshot, so the second ask is the same object — not a second query
    /// and, more to the point, not a second reading of the rate. True of each of the two.
    /// </summary>
    [RequiresDockerFact]
    public async Task EachBoardIsBuiltOnce_AndHandedBackAfterwards()
    {
        var coin = await SeedAsync();

        var user = FakeCurrentUser.OnTenant(Us);
        await using var db = fixture.CreateContext(user);
        var valuer = ValuerOn(db, StubGoldCoinCatalog.Holding(coin));

        Assert.Same(
            await valuer.DocumentBoardAsync(CancellationToken.None),
            await valuer.DocumentBoardAsync(CancellationToken.None)
        );
        Assert.Same(
            await valuer.HoldingsBoardAsync(CancellationToken.None),
            await valuer.HoldingsBoardAsync(CancellationToken.None)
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
        var rates = new FineGramRates(feed);
        var valuer = new Valuer(RateSheets.Fresh(db), StubGoldCoinCatalog.Holding(coin), rates);

        await valuer.DocumentBoardAsync(CancellationToken.None);

        Assert.Throws<InvalidOperationException>(() => rates.Declare(DisplayCurrency.TRY, TypedHasAltin));
    }

    /// <summary>
    /// The board a fiş is sealed on, for this tenant, with the typed gold rate declared first — as a handler must.
    /// </summary>
    private Task<ValuationBoard> BoardAsync(GoldCoin coin, GoldCoin? alsoInCatalog = null) =>
        BoardAsync(coin, alsoInCatalog, valuer => valuer.DocumentBoardAsync(CancellationToken.None));

    private async Task<ValuationBoard> BoardAsync(
        GoldCoin coin,
        GoldCoin? alsoInCatalog,
        Func<Valuer, Task<ValuationBoard>> read
    )
    {
        var user = FakeCurrentUser.OnTenant(Us);
        await using var db = fixture.CreateContext(user);

        var catalog = alsoInCatalog is null
            ? StubGoldCoinCatalog.Holding(coin)
            : new StubGoldCoinCatalog(
                new Dictionary<int, GoldCoin> { [coin.Id] = coin, [alsoInCatalog.Id] = alsoInCatalog }
            );

        return await read(ValuerOn(db, catalog));
    }

    /// <summary>The board this tenant's holdings are counted on — the same request, asked the other question.</summary>
    private Task<ValuationBoard> HoldingsBoardAsync(GoldCoin coin) =>
        BoardAsync(coin, alsoInCatalog: null, valuer => valuer.HoldingsBoardAsync(CancellationToken.None));

    private static Valuer ValuerOn(IApplicationDbContext db, StubGoldCoinCatalog catalog)
    {
        var feed = new StubExchangeRateService(gramRate: null, silverGramRate: HasGumusTry);
        var rates = new FineGramRates(feed);

        // What the counter typed, declared before anything reads — the obligation DocumentBoardAsync and
        // HoldingsBoardAsync both name.
        rates.Declare(DisplayCurrency.TRY, TypedHasAltin);

        return new Valuer(RateSheets.Fresh(db), catalog, rates);
    }

    /// <summary>This tenant's own has fiyatı for one register, in lira. Replaced, not added to.</summary>
    private async Task SeedFineRateAsync(FineMetal metal, decimal gramPrice)
    {
        await using var db = fixture.CreateContext();

        await db
            .TenantFineRates.IgnoreQueryFilters()
            .Where(r => r.TenantId == Us && r.Metal == metal && r.Currency == DisplayCurrency.TRY)
            .ExecuteDeleteAsync(CancellationToken.None);

        db.TenantFineRates.Add(
            new TenantFineRate
            {
                TenantId = Us,
                Metal = metal,
                Currency = DisplayCurrency.TRY,
                GramPrice = gramPrice,
                // A figure counts only on the day it is for — see TenantFineRate.Day.
                Day = TimeProvider.System.GetTenantToday(),
            }
        );

        await db.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>
    /// Takes this tenant's has fiyatları out. A test that reads the holdings board starts from none: a row
    /// a neighbour in this class left behind would otherwise decide what "a pair the tenant has not set" means.
    /// </summary>
    private async Task ClearFineRatesAsync()
    {
        await using var db = fixture.CreateContext();

        await db
            .TenantFineRates.IgnoreQueryFilters()
            .Where(r => r.TenantId == Us)
            .ExecuteDeleteAsync(CancellationToken.None);
    }

    /// <summary>This tenant's çarpan for one karat of gold, priced at its çarpan on both sides. Replaced, not added to.</summary>
    private async Task SeedGoldRateAsync(Karat purity, decimal pureFineness)
    {
        await using var db = fixture.CreateContext();

        await db
            .TenantGoldRates.IgnoreQueryFilters()
            .Where(r => r.TenantId == Us && r.Purity == purity)
            .ExecuteDeleteAsync(CancellationToken.None);

        db.TenantGoldRates.Add(
            new TenantGoldRate
            {
                TenantId = Us,
                Purity = purity,
                BuyFineness = pureFineness,
                SellFineness = pureFineness,
                PureFineness = pureFineness,
            }
        );

        await db.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>This tenant's 21K milyem and its çarpan for one coin. Replaced, not added to.</summary>
    private async Task<GoldCoin> SeedAsync()
    {
        await using var db = fixture.CreateContext();

        await db
            .TenantGoldRates.IgnoreQueryFilters()
            .Where(rate => rate.Purity == Configured)
            .ExecuteDeleteAsync(CancellationToken.None);

        db.TenantGoldRates.Add(
            new TenantGoldRate
            {
                TenantId = Us,
                Purity = Configured,
                BuyFineness = 0.8500m,
                SellFineness = Configured.GetFineness(),
                PureFineness = OurPureFineness,
            }
        );

        // A coin row of its own each time, so the unique (TenantId, GoldCoinId) index cannot collide
        // across the tests in this class. The catalog figure is the market's 1.605; the tenant counts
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
