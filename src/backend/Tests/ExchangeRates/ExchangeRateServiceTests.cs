using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.ExchangeRates.GetStatus;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Services.ExchangeRates;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuyumSmart.Tests.ExchangeRates;

/// <summary>
/// Pins <c>CodeFor</c>'s <c>(SettlementUnit, DisplayCurrency) → CurrencyCode</c> mapping and
/// <see cref="ExchangeRateService.GetLastKnownMetalGramRateAsync"/>'s ordering, through the two public
/// methods that share the mapping — <c>CodeFor</c> stays private by design, so nothing here calls it
/// directly (Task 7 review) — and pins that every read of the table, the rate bar included, survives rows
/// stored under codes <see cref="CurrencyCode"/> no longer has.
/// </summary>
/// <remarks>
/// <para><b>Why a real SQL Server, same as <see cref="RateStoreTests"/>.</b>
/// <see cref="ExchangeRateService.GetMetalGramRateAsync"/> reaches <see cref="RateStore"/>'s
/// hand-written <c>CROSS APPLY … TOP (n)</c> SQL, which no in-memory or SQLite provider executes — so
/// even the tests here that only touch <c>GetLastKnownMetalGramRateAsync</c>'s plain LINQ read use the
/// same fixture, for one database shared by the whole class rather than two.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class ExchangeRateServiceTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 8, 30, 12, 0, 0, TimeSpan.Zero);

    private static ExchangeRate Row(
        CurrencyCode code,
        decimal buy,
        DateTimeOffset queryDate,
        DateTimeOffset? rateDate = null,
        Provider provider = Provider.Harem
    ) =>
        new()
        {
            Provider = provider,
            CurrencyCode = code,
            BuyingPrice = buy,
            SellingPrice = buy + 10m,
            QueryDate = queryDate,
            RateDate = rateDate ?? queryDate,
        };

    /// <summary>Seeds a clean table with <paramref name="rows"/> and returns a real service over it.</summary>
    private async Task<ExchangeRateService> BuildAsync(
        IEnumerable<ExchangeRate> rows,
        HybridCache? cache = null,
        RateFeed? feed = null,
        RateLocks? locks = null,
        ExchangeRateOptions? options = null,
        string? environment = null
    )
    {
        var db = fixture.CreateContext();

        // Global rather than tenant-scoped, same as RateStoreTests: a neighbouring test's rows would
        // otherwise become part of this one's feed history.
        await db.ExchangeRates.ExecuteDeleteAsync();
        db.ExchangeRates.AddRange(rows);
        await db.SaveChangesAsync();

        return Service(db, cache ?? CreateHybridCache(), feed ?? new RateFeed(), locks, options, environment);
    }

    /// <summary>One request's service over what the process shares: the cache, the feed, the lock table.</summary>
    private static ExchangeRateService Service(
        ApplicationDbContext db,
        HybridCache cache,
        RateFeed feed,
        RateLocks? locks = null,
        ExchangeRateOptions? options = null,
        string? environment = null
    ) =>
        LiveExchangeRates.Service(
            db,
            Now,
            cache,
            feed,
            locks ?? new RateLocks(new FixedTimeProvider(Now)),
            options,
            environment
        );

    // A throwaway in-process HybridCache, unconnected to any other test's — CodeFor's tests never
    // reach it, and the one test that does (No_chosen_rate_is_null_not_a_thrown_exception) needs an
    // empty one, not a cache that might still hold another test's snapshot under the same key.
    private static HybridCache CreateHybridCache() => LiveExchangeRates.NewCache();

    /// <summary>A new row reaches the next request at once — not when the copy's lifetime runs out.</summary>
    [RequiresDockerFact]
    public async Task ANewRow_ReachesTheNextRequest_OnceTheFeedMoves()
    {
        var cache = CreateHybridCache();
        var feed = new RateFeed();
        var first = await BuildAsync([Row(CurrencyCode.HAS_ALTIN, 6_700m, Now.AddSeconds(-2))], cache, feed);
        Assert.Equal(
            6_700m,
            (await first.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, DisplayCurrency.TRY))!.Price
        );

        var db = fixture.CreateContext();
        var newer = Row(CurrencyCode.HAS_ALTIN, 6_710m, Now.AddSeconds(-1));
        db.ExchangeRates.Add(newer);
        await db.SaveChangesAsync();

        var stillCopied = Service(fixture.CreateContext(), cache, feed);
        Assert.Equal(
            6_700m,
            (await stillCopied.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, DisplayCurrency.TRY))!.Price
        );

        feed.Advance(newer.Id);

        var next = Service(fixture.CreateContext(), cache, feed);
        Assert.Equal(
            6_710m,
            (await next.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, DisplayCurrency.TRY))!.Price
        );
    }

    /// <summary>One request prices from one copy; a new copy carries a new stamp.</summary>
    [RequiresDockerFact]
    public async Task TheStamp_IsTheCopys_AndMovesWithIt()
    {
        var cache = CreateHybridCache();
        var feed = new RateFeed();
        var service = await BuildAsync([Row(CurrencyCode.HAS_ALTIN, 6_700m, Now.AddSeconds(-2))], cache, feed);

        var stamp = await service.GetSnapshotStampAsync();
        Assert.Equal(stamp, await service.GetSnapshotStampAsync());
        Assert.Equal(stamp, await Service(fixture.CreateContext(), cache, feed).GetSnapshotStampAsync());

        feed.Advance(long.MaxValue - 1);

        Assert.NotEqual(stamp, await Service(fixture.CreateContext(), cache, feed).GetSnapshotStampAsync());
    }

    /// <summary>Before the watcher's first read the version is 0, and pricing still works.</summary>
    [RequiresDockerFact]
    public async Task BeforeTheWatchersFirstRead_PricesStillCome()
    {
        var service = await BuildAsync([Row(CurrencyCode.HAS_ALTIN, 6_700m, Now.AddSeconds(-2))]);

        Assert.Equal(
            6_700m,
            (await service.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, DisplayCurrency.TRY))!.Price
        );
    }

    /// <summary>
    /// A basket's lock holds the copy it was priced on: a request that pins it answers from that copy,
    /// whatever the table says by then.
    /// </summary>
    [RequiresDockerFact]
    public async Task APinnedRequest_AnswersFromTheLockedCopy_WhateverTheFeedSaysNow()
    {
        var cache = CreateHybridCache();
        var feed = new RateFeed();
        var locks = new RateLocks(new FixedTimeProvider(Now));
        var first = await BuildAsync([Row(CurrencyCode.HAS_ALTIN, 6_645.74m, Now.AddSeconds(-5))], cache, feed, locks);

        var opened = await first.OpenLockAsync();
        var lockedStamp = await first.GetSnapshotStampAsync();

        var db = fixture.CreateContext();
        var newer = Row(CurrencyCode.HAS_ALTIN, 6_647.03m, Now.AddSeconds(-1));
        db.ExchangeRates.Add(newer);
        await db.SaveChangesAsync();
        feed.Advance(newer.Id);

        // A request that carries no lock reads the newer row…
        var live = Service(fixture.CreateContext(), cache, feed, locks);
        Assert.Equal(
            6_647.03m,
            (await live.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, DisplayCurrency.TRY))!.Price
        );

        // …and one pinned to the lock reads the copy the basket was priced on, through every door.
        var pinned = Service(fixture.CreateContext(), cache, feed, locks);
        Assert.True(pinned.TryPin(opened.Id));

        Assert.Equal(
            6_645.74m,
            (await pinned.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, DisplayCurrency.TRY))!.Price
        );
        Assert.Equal(6_645.74m, (await pinned.GetMetalRatesAsync(DisplayCurrency.TRY)).Gold!.Price);
        Assert.Equal(6_645.74m, (await pinned.GetPairSnapshotAsync(CurrencyCode.HAS_ALTIN)).ChosenRate!.BuyingPrice);

        // The stamp is the copy's own, so anything keyed on it is keyed on the copy actually priced from.
        Assert.Equal(lockedStamp, await pinned.GetSnapshotStampAsync());
    }

    /// <summary>
    /// <b>Pin before reading anything.</b> A pin that arrived after the first read could not change what
    /// was already priced, so it is refused out loud rather than quietly dropped.
    /// </summary>
    [RequiresDockerFact]
    public async Task APinAfterTheCopyWasRead_IsRefused()
    {
        var locks = new RateLocks(new FixedTimeProvider(Now));
        var service = await BuildAsync([Row(CurrencyCode.HAS_ALTIN, 6_700m, Now.AddSeconds(-2))], locks: locks);

        // Opening a lock reads the copy, which settles it for this unit of work.
        var opened = await service.OpenLockAsync();

        Assert.Throws<InvalidOperationException>(() => service.TryPin(opened.Id));
    }

    /// <summary>
    /// <b>A pin settles the copy as a read does.</b> A request already pinned is refused a second pin — to
    /// the lock it holds or to another — and goes on answering from the copy it was pinned to first.
    /// </summary>
    [RequiresDockerFact]
    public async Task APinOnARequestAlreadyPinned_IsRefused()
    {
        var cache = CreateHybridCache();
        var feed = new RateFeed();
        var locks = new RateLocks(new FixedTimeProvider(Now));
        var first = await BuildAsync([Row(CurrencyCode.HAS_ALTIN, 6_645.74m, Now.AddSeconds(-5))], cache, feed, locks);
        var opened = await first.OpenLockAsync();

        // A second basket, priced after the feed moved, holds a lock on another copy.
        var db = fixture.CreateContext();
        var newer = Row(CurrencyCode.HAS_ALTIN, 6_647.03m, Now.AddSeconds(-1));
        db.ExchangeRates.Add(newer);
        await db.SaveChangesAsync();
        feed.Advance(newer.Id);
        var other = await Service(fixture.CreateContext(), cache, feed, locks).OpenLockAsync();

        var pinned = Service(fixture.CreateContext(), cache, feed, locks);
        Assert.True(pinned.TryPin(opened.Id));

        Assert.Throws<InvalidOperationException>(() => pinned.TryPin(opened.Id));
        Assert.Throws<InvalidOperationException>(() => pinned.TryPin(other.Id));

        Assert.Equal(
            6_645.74m,
            (await pinned.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, DisplayCurrency.TRY))!.Price
        );
    }

    /// <summary>A lock whose time is up, or an id nobody opened, pins nothing — and the request stays on the live copy.</summary>
    [RequiresDockerFact]
    public async Task AnExpiredOrUnknownLock_IsNotPinned()
    {
        var cache = CreateHybridCache();
        var feed = new RateFeed();
        var clock = new ManualTimeProvider(Now);
        var locks = new RateLocks(clock);
        var first = await BuildAsync([Row(CurrencyCode.HAS_ALTIN, 6_700m, Now.AddSeconds(-2))], cache, feed, locks);

        var opened = await first.OpenLockAsync();

        // The lifetime is the option's, counted from the moment of opening.
        var lifetime = TimeSpan.FromMinutes(new ExchangeRateOptions().RateLockMinutes);
        Assert.Equal(Now + lifetime, opened.ExpiresAt);

        clock.Advance(lifetime);

        var late = Service(fixture.CreateContext(), cache, feed, locks);
        Assert.False(late.TryPin(opened.Id));
        Assert.False(late.TryPin(Guid.NewGuid()));

        Assert.Equal(
            6_700m,
            (await late.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, DisplayCurrency.TRY))!.Price
        );
    }

    /// <summary>
    /// A pinned request reads a copy some lock already holds. Locking that copy again would give it a
    /// fresh lifetime, and a rate could be kept for as long as somebody kept asking.
    /// </summary>
    [RequiresDockerFact]
    public async Task APinnedRequest_CannotOpenALockOfItsOwn()
    {
        var cache = CreateHybridCache();
        var feed = new RateFeed();
        var locks = new RateLocks(new FixedTimeProvider(Now));
        var first = await BuildAsync([Row(CurrencyCode.HAS_ALTIN, 6_700m, Now.AddSeconds(-2))], cache, feed, locks);
        var opened = await first.OpenLockAsync();

        var pinned = Service(fixture.CreateContext(), cache, feed, locks);
        Assert.True(pinned.TryPin(opened.Id));

        await Assert.ThrowsAsync<InvalidOperationException>(() => pinned.OpenLockAsync());
    }

    [RequiresDockerFact]
    public async Task CodeFor_resolves_each_metal_and_currency_to_its_own_instrument()
    {
        var service = await BuildAsync([
            Row(CurrencyCode.HAS_ALTIN, 4850m, Now),
            Row(CurrencyCode.HAS_USD, 150m, Now),
            Row(CurrencyCode.HAS_EUR, 140m, Now),
            Row(CurrencyCode.GUMUS_TL, 52m, Now),
            Row(CurrencyCode.XAG_USD, 1.6m, Now),
            Row(CurrencyCode.XAG_EUR, 1.5m, Now),
        ]);

        // If CodeFor crossed a wire — silver reading gold's row, or one currency reading another's —
        // one of these would come back with a neighbour's price instead of its own, or null.
        Assert.Equal(4850m, await PriceAsync(service, SettlementUnit.PureGoldGram, DisplayCurrency.TRY));
        Assert.Equal(150m, await PriceAsync(service, SettlementUnit.PureGoldGram, DisplayCurrency.USD));
        Assert.Equal(140m, await PriceAsync(service, SettlementUnit.PureGoldGram, DisplayCurrency.EUR));
        Assert.Equal(52m, await PriceAsync(service, SettlementUnit.PureSilverGram, DisplayCurrency.TRY));
        Assert.Equal(1.6m, await PriceAsync(service, SettlementUnit.PureSilverGram, DisplayCurrency.USD));
        Assert.Equal(1.5m, await PriceAsync(service, SettlementUnit.PureSilverGram, DisplayCurrency.EUR));

        static async Task<decimal?> PriceAsync(
            ExchangeRateService service,
            SettlementUnit unit,
            DisplayCurrency currency
        ) => (await service.GetLastKnownMetalGramRateAsync(unit, currency, default))?.Price;
    }

    [RequiresDockerFact]
    public async Task No_chosen_rate_is_null_not_a_thrown_exception()
    {
        // An empty table: RateStore's snapshot has nothing for HAS_ALTIN from any provider, so
        // PairSnapshot.Resolve's Chosen is null. GetMetalGramRateAsync's refactored body —
        // TradedRateAsync(CodeFor(metalUnit, currency)) — has to propagate that null cleanly rather
        // than faulting on the ExchangeRate? TradedRateAsync hands back.
        var service = await BuildAsync([]);

        Assert.Null(await service.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, DisplayCurrency.TRY, default));
    }

    [RequiresDockerFact]
    public async Task LastKnown_orders_by_QueryDate_not_RateDate()
    {
        // RateDate says the opposite of QueryDate on purpose: ordering by RateDate would return the
        // 4800 row instead — QueryDate is "the moment it was read", which is this method's own claim.
        var service = await BuildAsync([
            Row(CurrencyCode.HAS_ALTIN, 4800m, queryDate: Now.AddMinutes(-1), rateDate: Now),
            Row(CurrencyCode.HAS_ALTIN, 4850m, queryDate: Now, rateDate: Now.AddMinutes(-1)),
        ]);

        var result = await service.GetLastKnownMetalGramRateAsync(
            SettlementUnit.PureGoldGram,
            DisplayCurrency.TRY,
            default
        );

        Assert.NotNull(result);
        Assert.Equal(4850m, result.Price);
        Assert.Equal(Now, result.AsOf);
    }

    /// <summary>
    /// The read is asked once per provider; the newest priced row across them is the answer, whichever
    /// feed wrote it — the same row one ORDER BY over the whole table would pick.
    /// </summary>
    [RequiresDockerFact]
    public async Task LastKnown_takes_the_newest_priced_row_across_providers()
    {
        var service = await BuildAsync([
            Row(CurrencyCode.HAS_ALTIN, 4800m, queryDate: Now.AddMinutes(-2)),
            Row(CurrencyCode.HAS_ALTIN, 4900m, queryDate: Now.AddMinutes(-1), provider: Provider.Secondary),
            // Newest of all, but unpriced — a provider answering with zero is not a reading.
            Row(CurrencyCode.HAS_ALTIN, 0m, queryDate: Now),
        ]);

        var result = await service.GetLastKnownMetalGramRateAsync(
            SettlementUnit.PureGoldGram,
            DisplayCurrency.TRY,
            default
        );

        Assert.NotNull(result);
        Assert.Equal(4900m, result.Price);
        Assert.Equal(Provider.Secondary, result.Provider);
    }

    [RequiresDockerFact]
    public async Task LastKnown_breaks_a_QueryDate_tie_by_the_newer_row()
    {
        // A batch written in one transaction shares a QueryDate — RateStore.LoadAsync's own tiebreak
        // exists for the identical case. Without one, the figure the jeweler is shown could flip
        // between two reads of identical data.
        var service = await BuildAsync([
            Row(CurrencyCode.HAS_ALTIN, 4800m, queryDate: Now),
            Row(CurrencyCode.HAS_ALTIN, 4850m, queryDate: Now),
        ]);

        var result = await service.GetLastKnownMetalGramRateAsync(
            SettlementUnit.PureGoldGram,
            DisplayCurrency.TRY,
            default
        );

        Assert.NotNull(result);
        Assert.Equal(4850m, result.Price);
    }

    /// <summary>
    /// The prod shape of has altın in euro: <c>DS_EURPURE</c>, stored per kilogram as the provider
    /// publishes it. Read back per gram, or the has fiyatı screen and its digit-slip check measure a euro
    /// gram against a kilo.
    /// </summary>
    [RequiresDockerFact]
    public async Task LastKnown_reads_a_kilo_quoted_symbol_per_gram()
    {
        var row = Row(CurrencyCode.HAS_EUR, 120680m, queryDate: Now);
        row.SourceSymbol = "DS_EURPURE";
        var service = await BuildAsync([row]);

        var result = await service.GetLastKnownMetalGramRateAsync(
            SettlementUnit.PureGoldGram,
            DisplayCurrency.EUR,
            default
        );

        Assert.NotNull(result);
        Assert.Equal(120.68m, result.Price);
    }

    /// <summary>
    /// Writes the retired coin quotes the external writer may still insert, newer than anything else in
    /// the table, under codes <see cref="CurrencyCode"/> no longer has.
    /// </summary>
    /// <remarks>
    /// Raw SQL because EF cannot write a name the enum does not have — and could not read one back
    /// either: materialising such a row throws, which is the outage these tests guard against.
    /// </remarks>
    private async Task InsertRetiredCoinQuotesAsync()
    {
        await using var db = fixture.CreateContext();
        var newest = Now.AddSeconds(1);

        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO [ExchangeRates] ([Provider], [CurrencyCode], [SourceSymbol], [BuyingPrice], [SellingPrice], [RateDate], [QueryDate])
            VALUES (1, N'CEYREK_ESKI', N'CEYREK_ESKI', 10690, 10806, {newest}, {newest}),
                   (1, N'ATA5_YENI', N'ATA5_YENI', 220027, 223410, {newest}, {newest}),
                   (2, N'CEYREK_YENI', NULL, 10803, 10900, {newest}, {newest})
            """
        );
    }

    private static IEnumerable<ExchangeRate> TradedRows() =>
        [
            Row(CurrencyCode.HAS_ALTIN, 4850m, Now),
            Row(CurrencyCode.GUMUS_TL, 52m, Now),
            Row(CurrencyCode.USD_TRY, 41.1m, Now),
            Row(CurrencyCode.EUR_TRY, 47.2m, Now),
            Row(CurrencyCode.GRAM_ALTIN, 4840m, Now),
        ];

    [RequiresDockerFact]
    public async Task Every_read_answers_while_retired_coin_quotes_sit_in_the_table()
    {
        // Every public read of the service, each over the same table. One row the enum cannot name,
        // materialised anywhere, would fail the shared snapshot — and with it gold, silver and money.
        var service = await BuildAsync(TradedRows());
        await InsertRetiredCoinQuotesAsync();

        var metals = await service.GetMetalRatesAsync(DisplayCurrency.TRY);
        Assert.Equal(4850m, metals.Gold?.Price);
        Assert.Equal(52m, metals.Silver?.Price);

        // Money converts at the ask, which Row puts ten over the bid.
        var conversions = await service.GetConversionRatesAsync(DisplayCurrency.TRY);
        Assert.Equal(51.1m, conversions[DisplayCurrency.USD]);
        Assert.Equal(57.2m, conversions[DisplayCurrency.EUR]);

        Assert.Equal(
            4850m,
            (await service.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, DisplayCurrency.TRY))?.Price
        );

        // The last-known read looks past the freshness window for the newest row of one code; the retired
        // rows are the newest in the table and must not be what it finds.
        var lastKnown = await service.GetLastKnownMetalGramRateAsync(SettlementUnit.PureGoldGram, DisplayCurrency.TRY);
        Assert.Equal(4850m, lastKnown?.Price);
        Assert.Equal(Now, lastKnown?.AsOf);

        foreach (var code in Enum.GetValues<CurrencyCode>())
            Assert.Equal(code, (await service.GetPairSnapshotAsync(code)).Code);
    }

    [RequiresDockerFact]
    public async Task The_rate_bar_stays_healthy_while_retired_coin_quotes_sit_in_the_table()
    {
        // The status query turns any failure into an all-Unavailable, Unhealthy answer rather than throwing,
        // so a healthy answer with real prices is the proof that nothing underneath faulted.
        var service = await BuildAsync(TradedRows());
        await InsertRetiredCoinQuotesAsync();
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());

        var handler = new GetExchangeRateStatusQueryHandler(
            service,
            FakeCurrentUser.SuperAdmin(),
            db,
            new FakeLocalizer(),
            new FixedTimeProvider(Now),
            NullLogger<GetExchangeRateStatusQueryHandler>.Instance
        );

        var status = (await handler.Handle(new GetExchangeRateStatusQuery(), CancellationToken.None)).Value;

        Assert.Equal(HealthStatus.Healthy, status.Status);
        Assert.Equal(4850m, status.Gold.Price);
        Assert.Equal(52m, status.Silver.Price);
        Assert.Equal(41.1m, status.Fiat1.Price);
        Assert.Equal(Enum.GetValues<CurrencyCode>().Length, status.AllRates.Count);
        Assert.Equal(4840m, Assert.Single(status.AllRates, r => r.Pair == "GRAM/ALTIN").Price);
    }

    // ── ExchangeRate:SimulateOutage ──────────────────────────────────────────
    //
    // The feed's silence, rehearsed. The outside job writes the table at least once a minute on every
    // database a developer can reach, so no setting of the freshness window stages an outage. This switch
    // does — in Development, and nowhere else.

    private static ExchangeRateOptions Silenced => new() { SimulateOutage = true };

    /// <summary>The has altın rate a request finds, asked the way a priced read asks.</summary>
    private static async Task<decimal?> HasAltinAsync(ExchangeRateService service) =>
        (await service.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, DisplayCurrency.TRY))?.Price;

    [RequiresDockerFact]
    public async Task ASimulatedOutage_InDevelopment_LeavesEveryInstrumentUnavailable_AlthoughTheStoreHoldsFreshRows()
    {
        var cache = CreateHybridCache();
        var feed = new RateFeed();

        // The rows are in the table and a copy of them is already in the process's cache.
        var live = await BuildAsync(TradedRows(), cache, feed, environment: Environments.Development);
        Assert.Equal(4850m, await HasAltinAsync(live));

        var service = Service(
            fixture.CreateContext(),
            cache,
            feed,
            options: Silenced,
            environment: Environments.Development
        );

        // Through every door a price comes out of.
        Assert.Null(await HasAltinAsync(service));
        Assert.Null(await service.GetMetalGramRateAsync(SettlementUnit.PureSilverGram, DisplayCurrency.TRY));

        var metals = await service.GetMetalRatesAsync(DisplayCurrency.TRY);
        Assert.Null(metals.Gold);
        Assert.Null(metals.Silver);

        var conversions = await service.GetConversionRatesAsync(DisplayCurrency.TRY);
        Assert.Null(conversions[DisplayCurrency.USD]);
        Assert.Null(conversions[DisplayCurrency.EUR]);

        foreach (var code in Enum.GetValues<CurrencyCode>())
            Assert.True((await service.GetPairSnapshotAsync(code)).IsUnavailable, $"{code} still has a rate");

        // The rate bar reads the same silence: nothing to sell gold at, and no instrument with a price.
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        var handler = new GetExchangeRateStatusQueryHandler(
            service,
            FakeCurrentUser.SuperAdmin(),
            db,
            new FakeLocalizer(),
            new FixedTimeProvider(Now),
            NullLogger<GetExchangeRateStatusQueryHandler>.Instance
        );
        var status = (await handler.Handle(new GetExchangeRateStatusQuery(), CancellationToken.None)).Value;

        Assert.Equal(HealthStatus.Unhealthy, status.Status);
        Assert.Null(status.Gold.Price);
        Assert.Equal(Enum.GetValues<CurrencyCode>().Length, status.AllRates.Count);
        Assert.All(status.AllRates, rate => Assert.Null(rate.Price));

        // As in a real outage, what the feed last said is still on record — the figure the counter is
        // shown beside the box it types the rate in.
        var lastKnown = await service.GetLastKnownMetalGramRateAsync(SettlementUnit.PureGoldGram, DisplayCurrency.TRY);
        Assert.Equal(4850m, lastKnown?.Price);
    }

    /// <summary>A switch left on where a tenant sells would be a tenant that can price nothing: there it does nothing.</summary>
    [RequiresDockerFact]
    public async Task ASimulatedOutage_OutsideDevelopment_DoesNothing()
    {
        var production = await BuildAsync(TradedRows(), options: Silenced, environment: Environments.Production);

        Assert.Equal(4850m, await HasAltinAsync(production));
        Assert.Equal(52m, (await production.GetMetalRatesAsync(DisplayCurrency.TRY)).Silver?.Price);

        var staging = Service(
            fixture.CreateContext(),
            CreateHybridCache(),
            new RateFeed(),
            options: Silenced,
            environment: Environments.Staging
        );

        Assert.Equal(4850m, await HasAltinAsync(staging));
    }

    [RequiresDockerFact]
    public async Task WithTheOutageSwitchOff_DevelopmentReadsTheRowsAsUsual()
    {
        var service = await BuildAsync(TradedRows(), environment: Environments.Development);

        Assert.Equal(4850m, await HasAltinAsync(service));
        Assert.Equal(52m, (await service.GetMetalRatesAsync(DisplayCurrency.TRY)).Silver?.Price);
        Assert.Equal(51.1m, (await service.GetConversionRatesAsync(DisplayCurrency.TRY))[DisplayCurrency.USD]);
    }

    /// <summary>
    /// A lock opened in the rehearsed silence is silent for as long as it lives — the basket priced on it
    /// finds no rate, which is what asks the counter for one and a scanned piece for its price.
    /// </summary>
    [RequiresDockerFact]
    public async Task ALockOpenedInASimulatedOutage_HoldsThatSilence()
    {
        var cache = CreateHybridCache();
        var feed = new RateFeed();
        var locks = new RateLocks(new FixedTimeProvider(Now));
        var silenced = await BuildAsync(TradedRows(), cache, feed, locks, Silenced, Environments.Development);

        var opened = await silenced.OpenLockAsync();

        // Read with the switch off, so the silence can only be the copy the lock holds.
        var pinned = Service(fixture.CreateContext(), cache, feed, locks, environment: Environments.Development);
        Assert.True(pinned.TryPin(opened.Id));

        Assert.Null(await HasAltinAsync(pinned));
        Assert.Null((await pinned.GetMetalRatesAsync(DisplayCurrency.TRY)).Gold);
        Assert.True((await pinned.GetPairSnapshotAsync(CurrencyCode.HAS_ALTIN)).IsUnavailable);
        Assert.Equal(await silenced.GetSnapshotStampAsync(), await pinned.GetSnapshotStampAsync());

        // Nothing was written and nothing was cached for it: a request that carries no lock, read with the
        // switch off, finds the rows.
        var live = Service(fixture.CreateContext(), cache, feed, locks, environment: Environments.Development);
        Assert.Equal(4850m, await HasAltinAsync(live));
    }

    /// <summary>
    /// As when the outside job really stops: a lock opened while the feed still spoke keeps the copy it was
    /// opened on, and the basket priced on it is sealed at those rates.
    /// </summary>
    [RequiresDockerFact]
    public async Task ALockOpenedBeforeASimulatedOutage_KeepsItsRates()
    {
        var cache = CreateHybridCache();
        var feed = new RateFeed();
        var locks = new RateLocks(new FixedTimeProvider(Now));
        var live = await BuildAsync(TradedRows(), cache, feed, locks, environment: Environments.Development);

        var opened = await live.OpenLockAsync();

        var pinned = Service(fixture.CreateContext(), cache, feed, locks, Silenced, Environments.Development);
        Assert.True(pinned.TryPin(opened.Id));

        Assert.Equal(4850m, await HasAltinAsync(pinned));
    }
}
