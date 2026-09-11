using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Infrastructure.Services.ExchangeRates;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.ExchangeRates;

/// <summary>
/// Pins <c>CodeFor</c>'s <c>(SettlementUnit, DisplayCurrency) → CurrencyCode</c> mapping and
/// <see cref="ExchangeRateService.GetLastKnownMetalGramRateAsync"/>'s ordering, through the two public
/// methods that share the mapping — <c>CodeFor</c> stays private by design, so nothing here calls it
/// directly (Task 7 review).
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
        DateTimeOffset? rateDate = null
    ) =>
        new()
        {
            Provider = Provider.Harem,
            CurrencyCode = code,
            BuyingPrice = buy,
            SellingPrice = buy + 10m,
            QueryDate = queryDate,
            RateDate = rateDate ?? queryDate,
        };

    /// <summary>Seeds a clean table with <paramref name="rows"/> and returns a real service over it.</summary>
    private async Task<ExchangeRateService> BuildAsync(IEnumerable<ExchangeRate> rows)
    {
        var db = fixture.CreateContext();

        // Global rather than tenant-scoped, same as RateStoreTests: a neighbouring test's rows would
        // otherwise become part of this one's feed history.
        await db.ExchangeRates.ExecuteDeleteAsync();
        db.ExchangeRates.AddRange(rows);
        await db.SaveChangesAsync();

        var store = new RateStore(db, new FixedTimeProvider(Now));
        var options = new FixedOptionsSnapshot<ExchangeRateOptions>(new ExchangeRateOptions());

        return new ExchangeRateService(new OneStoreScopeFactory(store), db, options, CreateHybridCache());
    }

    /// <summary>
    /// Hands the seeded <see cref="RateStore"/> to the cache factory, which resolves one per load.
    /// </summary>
    /// <remarks>
    /// The service takes a scope factory rather than a store because a HybridCache load outlives the
    /// request that started it — see <c>ExchangeRateService.LoadAsync</c>. A test has one store and
    /// one context, so every "scope" here is the same thing; hand-written rather than a container,
    /// so it cannot quietly resolve anything the production factory does not ask for.
    /// </remarks>
    private sealed class OneStoreScopeFactory(RateStore store) : IServiceScopeFactory, IServiceScope, IServiceProvider
    {
        public IServiceScope CreateScope() => this;

        public IServiceProvider ServiceProvider => this;

        public object? GetService(Type serviceType) => serviceType == typeof(RateStore) ? store : null;

        public void Dispose() { }
    }

    // A throwaway in-process HybridCache, unconnected to any other test's — CodeFor's tests never
    // reach it, and the one test that does (No_chosen_rate_is_null_not_a_thrown_exception) needs an
    // empty one, not a cache that might still hold another test's snapshot under the same key.
    private static HybridCache CreateHybridCache()
    {
        var services = new ServiceCollection();
        services.AddHybridCache();
        return services.BuildServiceProvider().GetRequiredService<HybridCache>();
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
    /// An <see cref="IOptionsSnapshot{T}"/> over one fixed value, for constructing
    /// <see cref="ExchangeRateService"/> outside DI. Kept local rather than added to
    /// <c>TestSupport</c>'s <see cref="StaticOptionsMonitor{T}"/> — that one was extracted after four
    /// duplicates; this is the first place anything needs an <see cref="IOptionsSnapshot{T}"/> double.
    /// </summary>
    private sealed class FixedOptionsSnapshot<T>(T value) : IOptionsSnapshot<T>
        where T : class
    {
        public T Value { get; } = value;

        public T Get(string? name) => Value;
    }
}
