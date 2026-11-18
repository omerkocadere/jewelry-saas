using System.Collections.Frozen;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Infrastructure.Services.ExchangeRates;

/// <summary>
/// Serves every price the application reads off the market feed.
/// </summary>
/// <remarks>
/// <para><b>One database read serves a whole request, and usually a burst of them.</b> A product list
/// prices dozens of rows and the status screen asks about fourteen instruments; each of those used
/// to be a question. Instead the newest readings for every pair are loaded once into an immutable
/// snapshot, memoised for the request and shared process-wide for
/// <see cref="ExchangeRateOptions.SnapshotCacheTtlSeconds"/>, and every method here answers from it.</para>
///
/// <para><b>This class decides nothing.</b> Which instrument answers a question is
/// <see cref="RatePairs"/>; whether a reading can be trusted is <see cref="RateVerdict"/>; which
/// provider to trade on is <see cref="PairSnapshot"/>; how to read a windowed, cached snapshot of the
/// table is <see cref="RateStore"/> — resolved per load from a scope of its own, for the reason
/// <see cref="LoadAsync"/> gives. Each of those is pure or single-purpose and tested on its own.
/// What is left here — and all that should be — is caching and composition.</para>
///
/// <para>The one exception is <see cref="GetLastKnownMetalGramRateAsync"/>: a single row read
/// straight off <c>dbContext</c>, with no window and no cache, because the whole point of that read
/// is to ignore the freshness cutoff <see cref="RateStore"/> exists to apply.</para>
///
/// <para><b>The copy's key carries the feed's version</b> (<see cref="RateFeedWatcher"/>): a new row
/// reaches the next request within a second; the TTL stays as the fallback when the watcher is not
/// running.</para>
///
/// <para><b>A rate lock pins the copy.</b> A basket is priced over several requests and its fiş sealed
/// on one more, and each would otherwise read whichever copy is newest — a price quoted at one rate and
/// a seal at another. <see cref="OpenLockAsync"/> files the copy this request read under an id, and
/// <see cref="TryPin"/> makes a later request's memo that same copy: every method here then answers
/// from it, and neither the cache nor the feed's version is asked. <see cref="RateLocks"/> holds them.</para>
///
/// <para><b>An outage can be rehearsed.</b> With <see cref="ExchangeRateOptions.SimulateOutage"/> on, in
/// Development and nowhere else, <see cref="LoadAsync"/> hands out a copy with no reading in it — the one
/// place a copy comes from, so every reader meets the same silence.</para>
/// </remarks>
public sealed class ExchangeRateService(
    IDataScopeRunner scopes,
    IApplicationDbContext dbContext,
    IOptionsSnapshot<ExchangeRateOptions> options,
    HybridCache hybridCache,
    IRateFeed feed,
    RateLocks locks,
    IHostEnvironment environment
) : IExchangeRateService
{
    private const string SnapshotCacheKey = "exchange-rate-snapshot";

    // Rises with every load, process-wide: the stamp a copy carries. From a random origin, not zero: the
    // stamp keys the price boards' cache, and a count restarted by a new process would meet keys an earlier
    // one wrote — or, with a distributed cache, a copy another process loaded would carry a stamp this one
    // hands out to a different copy.
    private static long s_loads = Random.Shared.NextInt64();

    // The copy handed out while an outage is being rehearsed: no reading in it for any pair. One for the
    // process, so it carries one stamp and a board keyed on it is worked out once rather than once per
    // request. Declared under s_loads: it takes its stamp from the same count.
    private static readonly RateSnapshot s_silence = new(Interlocked.Increment(ref s_loads), []);

    // Memoised for the lifetime of the request: the copy the cache handed out, or the one a rate lock
    // pinned before anything was read. The whole copy rather than its two halves, because a lock needs
    // the object itself. No lock: this service is Scoped and a DbContext is not thread-safe, so
    // concurrent use of a single instance is already prevented a layer down.
    private RateSnapshot? _snapshot;

    // Whether that copy came from a rate lock rather than the cache. Such a request may not open a lock
    // of its own — see OpenLockAsync.
    private bool _pinned;

    private ExchangeRateOptions Options => options.Value;

    // -------------------------------------------------------------------------
    // Pricing
    // -------------------------------------------------------------------------

    public async Task<MetalRatesResult> GetMetalRatesAsync(
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    )
    {
        var gold = await TradedRateAsync(RatePairs.ForMetal(MetalType.Gold, currency), cancellationToken);
        var silver = await TradedRateAsync(RatePairs.ForMetal(MetalType.Silver, currency), cancellationToken);

        return new MetalRatesResult(AsMetalRate(gold), AsMetalRate(silver));

        static MetalRate? AsMetalRate(ExchangeRate? rate) =>
            rate is null ? null : new MetalRate(rate.BuyingPrice, rate.Provider, rate.QueryDate);
    }

    public async Task<IReadOnlyDictionary<DisplayCurrency, decimal?>> GetConversionRatesAsync(
        DisplayCurrency target,
        CancellationToken cancellationToken = default
    )
    {
        var factors = new Dictionary<DisplayCurrency, decimal?>(s_convertibleCurrencies.Length);

        foreach (var source in s_convertibleCurrencies)
            factors[source] = source == target ? 1.0m : await ConversionFactorAsync(source, target, cancellationToken);

        return factors;
    }

    /// <inheritdoc />
    public async Task<MetalRate?> GetMetalGramRateAsync(
        SettlementUnit metalUnit,
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    )
    {
        // CodeFor is the same lookup GetMetalRatesAsync makes for this metal, so this and product
        // pricing can never end up on different instruments: both resolve has, never a bar, through
        // RatePairs.ForMetal — there is exactly one place that mapping is spelled out.
        if (!metalUnit.IsMetal() || CodeFor(metalUnit, currency) is not { } code)
            throw new ArgumentException($"{metalUnit} is money, not a weight unit.", nameof(metalUnit));

        var rate = await TradedRateAsync(code, cancellationToken);

        return rate is null ? null : new MetalRate(rate.BuyingPrice, rate.Provider, rate.QueryDate);
    }

    /// <inheritdoc />
    public async Task<LastKnownMetalRate?> GetLastKnownMetalGramRateAsync(
        SettlementUnit metalUnit,
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    )
    {
        if (!metalUnit.IsMetal() || CodeFor(metalUnit, currency) is not { } code)
            return null;

        // Bypasses RateStore and the snapshot cache on purpose: RateStore.LoadAsync only ever returns
        // rows inside MaxRateAgeMinutes, and a stale row is exactly what this method exists to surface.
        // No caching either — this is read once, when the feed has already gone quiet, not on the hot
        // path a burst of product rows would hit.
        //
        // Ordered by QueryDate, not RateDate: QueryDate is when we looked, RateDate is when the feed
        // says the market moved, and HaremFeedMapper keeps the two apart on purpose so a provider
        // gone quiet while still answering can be told apart from one genuinely moving. Every other
        // newest-row decision in this subsystem (RateStore.LoadAsync's ORDER BY) already reads
        // QueryDate; "the moment it was read" in this method's own docblock is QueryDate too. The
        // (QueryDate, Id) tiebreak matches RateStore.LoadAsync for the same reason: a batch written in
        // one transaction shares a timestamp, and without it the figure shown could flip between two
        // reads of identical data.
        //
        // Asked once per provider, then the newest answer wins. Provider leads the snapshot index
        // (Provider, CurrencyCode, QueryDate), which covers every column read here, so each branch is a
        // backward seek that stops at its first priced row — and the newest across providers is the
        // row one ORDER BY over all of them would pick. Written without Provider, this read needed an
        // index of its own, and that index is what the snapshot query was once planned onto.
        var newestPerProvider = Enum.GetValues<Provider>()
            .Select(provider =>
                dbContext
                    .ExchangeRates.AsNoTracking()
                    .Where(r => r.Provider == provider && r.CurrencyCode == code && r.BuyingPrice > 0m)
                    .OrderByDescending(r => r.QueryDate)
                    .ThenByDescending(r => r.Id)
                    .Select(r => new
                    {
                        r.Id,
                        r.BuyingPrice,
                        r.QueryDate,
                        r.Provider,
                        r.SourceSymbol,
                    })
                    .Take(1)
            )
            .Aggregate(Queryable.Concat);

        var row = await newestPerProvider
            .OrderByDescending(r => r.QueryDate)
            .ThenByDescending(r => r.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return row is null
            ? null
            : new LastKnownMetalRate(
                FeedUnits.PerGram(row.SourceSymbol, row.BuyingPrice),
                row.QueryDate,
                row.Provider,
                row.SourceSymbol
            );
    }

    // -------------------------------------------------------------------------
    // Diagnostics
    // -------------------------------------------------------------------------

    /// <inheritdoc />
    public async Task<PairSnapshot> GetPairSnapshotAsync(
        CurrencyCode symbol,
        CancellationToken cancellationToken = default
    )
    {
        var snapshot = await LoadAsync(cancellationToken);

        return Resolve(snapshot.Frozen, symbol);
    }

    // -------------------------------------------------------------------------
    // Rate locks
    // -------------------------------------------------------------------------

    /// <inheritdoc />
    public async Task<RateLock> OpenLockAsync(CancellationToken cancellationToken = default)
    {
        // A pinned request reads a copy some lock already holds. Locking that copy again would hand it a
        // fresh lifetime, and a rate could then be kept for as long as somebody kept asking.
        if (_pinned)
            throw new InvalidOperationException(
                "This unit of work reads a pinned rate snapshot. A lock is opened on the live one."
            );

        var snapshot = await LoadAsync(cancellationToken);

        // The lifetime is read at the moment of opening, so an edited option reaches the next lock and
        // never one already running.
        return locks.Open(snapshot, TimeSpan.FromMinutes(Options.RateLockMinutes));
    }

    /// <inheritdoc />
    public bool TryPin(Guid lockId)
    {
        if (_snapshot is not null)
            throw new InvalidOperationException(
                "The rate snapshot was already settled on this unit of work. Pin before reading."
            );

        if (locks.Find(lockId) is not { } locked)
            return false;

        _snapshot = locked;
        _pinned = true;

        return true;
    }

    // -------------------------------------------------------------------------
    // Composition
    // -------------------------------------------------------------------------

    /// <summary>
    /// The instrument <paramref name="currency"/> converts into <paramref name="metalUnit"/> at, or
    /// <c>null</c> when <paramref name="metalUnit"/> is not a metal weight at all.
    /// </summary>
    /// <remarks>
    /// The one place <see cref="SettlementUnit"/> is turned into a <see cref="MetalType"/> for
    /// <see cref="RatePairs.ForMetal"/>. <see cref="GetMetalGramRateAsync"/> and
    /// <see cref="GetLastKnownMetalGramRateAsync"/> both take a <c>(SettlementUnit, DisplayCurrency)</c>
    /// pair and both call this rather than each spelling out the same selection — a second copy is
    /// exactly how a rate ends up read off the wrong symbol without anything downstream noticing.
    /// </remarks>
    private static CurrencyCode? CodeFor(SettlementUnit metalUnit, DisplayCurrency currency) =>
        metalUnit switch
        {
            SettlementUnit.PureGoldGram => RatePairs.ForMetal(MetalType.Gold, currency),
            SettlementUnit.PureSilverGram => RatePairs.ForMetal(MetalType.Silver, currency),
            _ => null,
        };

    /// <summary>The reading the counter should trade on for <paramref name="symbol"/>, if any.</summary>
    private async Task<ExchangeRate?> TradedRateAsync(CurrencyCode symbol, CancellationToken cancellationToken)
    {
        var snapshot = await LoadAsync(cancellationToken);

        return Resolve(snapshot.Frozen, symbol).ChosenRate;
    }

    /// <summary>
    /// Judges whatever the snapshot holds for <paramref name="symbol"/> and settles which feed to
    /// trade on.
    /// </summary>
    /// <remarks>
    /// Every declared feed is offered to <see cref="PairSnapshot.Resolve"/>, and the ones with no rows
    /// drop out there — this method does not decide which providers exist, only what they said.
    /// Verdicts are formed per read rather than cached with the rows, so a change to
    /// <see cref="ExchangeRateOptions.MaxDeviationPercentage"/> takes effect on the next request
    /// instead of waiting for the snapshot to turn over.
    /// </remarks>
    private PairSnapshot Resolve(FrozenDictionary<string, StoredRate> snapshot, CurrencyCode symbol)
    {
        var maxDeviation = Options.MaxDeviationPercentage;

        var readings = Enum.GetValues<Provider>()
            .Select(provider =>
            {
                var stored = snapshot.GetValueOrDefault(RateStore.KeyFor(provider, symbol));

                return stored is null
                    ? ProviderReading.Silent(provider)
                    : new ProviderReading(
                        provider,
                        stored.Latest,
                        RateVerdict.For(stored.Latest, stored.Baseline, maxDeviation)
                    );
            });

        return PairSnapshot.Resolve(symbol, readings, Options.AllowSecondaryProvider);
    }

    /// <summary>
    /// The multiplier that turns a price in <paramref name="from"/> into one in <paramref name="to"/>.
    /// </summary>
    /// <remarks>The ask, not the bid: a conversion buys the target currency.</remarks>
    private async Task<decimal?> ConversionFactorAsync(
        DisplayCurrency from,
        DisplayCurrency to,
        CancellationToken cancellationToken
    )
    {
        var (code, invert) = RatePairs.ForCross(from, to);
        var rate = await TradedRateAsync(code, cancellationToken);

        if (rate is not { SellingPrice: > 0 })
            return null;

        return invert ? 1 / rate.SellingPrice : rate.SellingPrice;
    }

    /// <summary>
    /// The snapshot, from the request memo — which a rate lock may have pinned — the process-wide
    /// cache, or the database, in that order. While an outage is being rehearsed
    /// (<see cref="ExchangeRateOptions.SimulateOutage"/>) a request with no memo is handed the silent copy
    /// instead.
    /// </summary>
    /// <remarks>
    /// <para><c>HybridCache</c> also collapses a stampede: on a cold cache one request loads and the
    /// rest wait on it rather than each opening its own query.</para>
    ///
    /// <para><b>The factory opens its own scope, and that is what stampede protection costs.</b> The
    /// shared operation outlives whichever caller happened to start it — the token it receives is
    /// cancelled only when <i>every</i> waiter has given up — so a <see cref="RateStore"/> captured
    /// from this request's scope can be asked to read through a <c>DbContext</c> that request has
    /// already disposed. One client disconnecting would then fail the load for everybody still
    /// waiting on it, surfacing as every instrument reading Unavailable: a dead feed, from a healthy
    /// one. A scope of its own lives exactly as long as the load and belongs to no request.</para>
    ///
    /// <para><b>That scope is the platform's</b> (<see cref="IDataScopeRunner.InPlatformAsync{T}"/>): the rates are
    /// the platform's own rows, and the copy serves every tenant alike, so no caller's scope is the load's.</para>
    /// </remarks>
    private async Task<RateSnapshot> LoadAsync(CancellationToken cancellationToken)
    {
        if (_snapshot is not null)
            return _snapshot;

        // Read the options once. The factory can run after this method's caller has moved on, and a
        // hot-reloaded appsettings.json must not build one snapshot to two different sets of numbers.
        var settings = Options;

        // An outage being rehearsed — ExchangeRateOptions.SimulateOutage, guarded twice as the dev feed is.
        // Here, where every copy comes from, so a live read, a lock opened now, the boards and the status
        // all meet one silence. Below the memo on purpose: a request pinned to a lock opened before it
        // still answers from that lock's copy, as it does when the outside job really stops. The cache is
        // neither asked nor written, so nothing of the rehearsal outlives the switch.
        if (settings.SimulateOutage && environment.IsDevelopment())
            return _snapshot = s_silence;

        // The key carries the feed's version: a new row makes a new key, so no load that began before the
        // row can be taken for the copy that includes it — the one a deletion could not rule out.
        return _snapshot = await hybridCache.GetOrCreateAsync(
            $"{SnapshotCacheKey}:{feed.Version}",
            (Scopes: scopes, settings.MaxRateAgeMinutes, settings.SnapshotRowsPerPair),
            static async (state, ct) =>
            {
                var rates = await state.Scopes.InPlatformAsync(services =>
                    services
                        .GetRequiredService<RateStore>()
                        .LoadAsync(state.MaxRateAgeMinutes, state.SnapshotRowsPerPair, ct)
                );

                return new RateSnapshot(Interlocked.Increment(ref s_loads), rates);
            },
            new HybridCacheEntryOptions { Expiration = TimeSpan.FromSeconds(settings.SnapshotCacheTtlSeconds) },
            cancellationToken: cancellationToken
        );
    }

    /// <inheritdoc />
    public async Task<long> GetSnapshotStampAsync(CancellationToken cancellationToken = default) =>
        (await LoadAsync(cancellationToken)).Stamp;

    // The currencies a tenant can price in. Static because the set is fixed and this is walked on
    // every product list.
    private static readonly DisplayCurrency[] s_convertibleCurrencies =
    [
        DisplayCurrency.TRY,
        DisplayCurrency.USD,
        DisplayCurrency.EUR,
    ];
}
