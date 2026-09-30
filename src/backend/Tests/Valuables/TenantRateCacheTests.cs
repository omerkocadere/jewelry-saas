using KuyumSmart.Application.Common;
using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.ValuationSettings.Common;
using KuyumSmart.Application.ValuationSettings.SaveSettings;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Infrastructure.Services.Caching;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// A shop's margins are read once and kept until they change — and a change is seen by the very next
/// request, the counter's included.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class TenantRateCacheTests(SqlServerFixture fixture)
{
    private const int Us = 41;
    private const int Them = 42;

    [RequiresDockerFact]
    public async Task TheNextRequest_ReadsTheMarginsFromTheCache_NotTheDatabase()
    {
        await SeedAsync(Us, sellMargin: 0.30m);
        var cache = new RecordingCache();
        var versions = new TenantRatesVersion();

        Assert.Equal(0.30m, await SellMarginAsync(Us, cache, versions));

        await DeleteMarginsAsync(Us);

        Assert.Equal(0.30m, await SellMarginAsync(Us, cache, versions));
    }

    [RequiresDockerFact]
    public async Task ASave_IsSeenByTheNextRequest()
    {
        await SeedAsync(Us, sellMargin: 0.30m);
        var cache = new RecordingCache();
        var versions = new TenantRatesVersion();
        Assert.Equal(0.30m, await SellMarginAsync(Us, cache, versions));

        var handler = new SaveValuationSettingsCommandHandler(
            fixture.CreateContext(FakeCurrentUser.OnTenant(Us)),
            FakeCurrentUser.OnTenant(Us),
            TimeProvider.System,
            versions
        );
        var saved = await handler.Handle(WithCurrencySellMargin(0.50m), CancellationToken.None);
        Assert.True(saved.IsSuccess);

        Assert.Equal(0.50m, await SellMarginAsync(Us, cache, versions));
    }

    [RequiresDockerFact]
    public async Task EachShop_SeesOnlyItsOwn_FromTheSameCache()
    {
        await SeedAsync(Us, sellMargin: 0.30m);
        await SeedAsync(Them, sellMargin: 0.90m);
        var cache = new RecordingCache();
        var versions = new TenantRatesVersion();

        Assert.Equal(0.30m, await SellMarginAsync(Us, cache, versions));
        Assert.Equal(0.90m, await SellMarginAsync(Them, cache, versions));
    }

    /// <summary>Midnight in Istanbul is 21:00 UTC: today's has fiyatı stops there, not three hours later.</summary>
    [RequiresDockerFact]
    public async Task TodaysHasFiyati_EndsAtMidnightInTheShop()
    {
        var beforeMidnight = new ManualTimeProvider(new DateTimeOffset(2026, 9, 29, 20, 59, 0, TimeSpan.Zero));
        await SeedFineRateAsync(Us, day: new DateOnly(2026, 9, 29));
        var cache = new RecordingCache();
        var versions = new TenantRatesVersion();

        Assert.NotEmpty(await FineRatesAsync(Us, cache, versions, beforeMidnight));

        beforeMidnight.Advance(TimeSpan.FromMinutes(2));

        Assert.Empty(await FineRatesAsync(Us, cache, versions, beforeMidnight));
    }

    /// <summary>A read that began before a save and lands after it cannot put the old margin back.</summary>
    [RequiresDockerFact]
    public async Task AReadRacingASave_CannotPutTheOldMarginBack()
    {
        await SeedAsync(Us, sellMargin: 0.30m);
        var cache = new RecordingCache();
        var versions = new TenantRatesVersion();
        var keyBeforeTheSave = CacheTags.ForTenant(
            Us,
            $"tenant-rates:{TimeProvider.System.GetShopToday():yyyy-MM-dd}:{versions.For(Us)}"
        );

        var handler = new SaveValuationSettingsCommandHandler(
            fixture.CreateContext(FakeCurrentUser.OnTenant(Us)),
            FakeCurrentUser.OnTenant(Us),
            TimeProvider.System,
            versions
        );
        Assert.True((await handler.Handle(WithCurrencySellMargin(0.50m), CancellationToken.None)).IsSuccess);

        // The racing read lands now, carrying what it read before the save.
        await cache.GetOrCreateAsync(
            keyBeforeTheSave,
            _ =>
                ValueTask.FromResult(
                    new TenantRateRows(
                        [],
                        [],
                        [],
                        [],
                        [
                            new TenantCurrencyRate
                            {
                                TenantId = Us,
                                Currency = SettlementUnit.USD,
                                SellMargin = 0.30m,
                            },
                        ],
                        []
                    )
                )
        );

        Assert.Equal(0.50m, await SellMarginAsync(Us, cache, versions));
    }

    /// <summary>
    /// <see cref="RecordingCache"/> keeps object references, so it cannot see a serialization defect in
    /// <see cref="TenantRateRows"/> — a shape that fails to round-trip through JSON would pass every
    /// other test in this class and still break the counter in production, where a real
    /// <see cref="HybridCache"/> is what every request shares.
    /// </summary>
    [RequiresDockerFact]
    public async Task ASecondSheet_ReadsTheSameValues_ThroughARealHybridCache()
    {
        var today = new DateOnly(2026, 9, 29);
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 9, 29, 10, 0, 0, TimeSpan.Zero));

        await SeedAsync(Us, sellMargin: 0.30m);
        await SeedFineRateAsync(Us, today);
        await SeedScrapAsync(Us, Karat.Karat22, pureFineness: 0.9160m);

        var services = new ServiceCollection();
        services.AddHybridCache();
        var cache = new HybridCacheService(services.BuildServiceProvider().GetRequiredService<HybridCache>());
        var versions = new TenantRatesVersion();

        var first = RateSheets.Fresh(
            fixture.CreateContext(FakeCurrentUser.OnTenant(Us)),
            FakeCurrentUser.OnTenant(Us),
            time,
            cache,
            versions
        );
        // Primes the real cache — the read this test actually verifies is the second, independent sheet.
        await first.ScrapAsync(CancellationToken.None);

        var second = RateSheets.Fresh(
            fixture.CreateContext(FakeCurrentUser.OnTenant(Us)),
            FakeCurrentUser.OnTenant(Us),
            time,
            cache,
            versions
        );

        var currencies = await second.CurrenciesAsync(CancellationToken.None);
        Assert.Equal(0.30m, currencies[SettlementUnit.USD].SellMargin);

        var scrap = await second.ScrapAsync(CancellationToken.None);
        Assert.Equal(0.9160m, scrap[Karat.Karat22].PureFineness);

        var fine = await second.FineRatesAsync(CancellationToken.None);
        Assert.Equal(today, fine[(FineMetal.Gold, DisplayCurrency.TRY)].Day);
    }

    private async Task<decimal?> SellMarginAsync(int tenant, RecordingCache cache, TenantRatesVersion versions)
    {
        var sheet = RateSheets.Fresh(
            fixture.CreateContext(FakeCurrentUser.OnTenant(tenant)),
            FakeCurrentUser.OnTenant(tenant),
            cache: cache,
            versions: versions
        );
        var currencies = await sheet.CurrenciesAsync(CancellationToken.None);
        return currencies.TryGetValue(SettlementUnit.USD, out var usd) ? usd.SellMargin : null;
    }

    private async Task<IReadOnlyDictionary<(FineMetal Metal, DisplayCurrency Currency), TenantFineRate>> FineRatesAsync(
        int tenant,
        RecordingCache cache,
        TenantRatesVersion versions,
        TimeProvider time
    ) =>
        await RateSheets
            .Fresh(
                fixture.CreateContext(FakeCurrentUser.OnTenant(tenant)),
                FakeCurrentUser.OnTenant(tenant),
                time,
                cache,
                versions
            )
            .FineRatesAsync(CancellationToken.None);

    private async Task SeedAsync(int tenant, decimal sellMargin)
    {
        await DeleteMarginsAsync(tenant);
        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(tenant));
        db.TenantCurrencyRates.Add(
            new TenantCurrencyRate
            {
                TenantId = tenant,
                Currency = SettlementUnit.USD,
                BuyMargin = 0.20m,
                SellMargin = sellMargin,
            }
        );
        await db.SaveChangesAsync();
    }

    private async Task DeleteMarginsAsync(int tenant)
    {
        await using var db = fixture.CreateContext();
        await db.TenantCurrencyRates.IgnoreQueryFilters().Where(r => r.TenantId == tenant).ExecuteDeleteAsync();
    }

    private async Task SeedFineRateAsync(int tenant, DateOnly day)
    {
        await using (var clear = fixture.CreateContext())
            await clear.TenantFineRates.IgnoreQueryFilters().Where(r => r.TenantId == tenant).ExecuteDeleteAsync();

        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(tenant));
        db.TenantFineRates.Add(
            new TenantFineRate
            {
                TenantId = tenant,
                Metal = FineMetal.Gold,
                Currency = DisplayCurrency.TRY,
                GramPrice = 6_700m,
                Day = day,
            }
        );
        await db.SaveChangesAsync();
    }

    private async Task SeedScrapAsync(int tenant, Karat purity, decimal pureFineness)
    {
        await using (var clear = fixture.CreateContext())
            await clear
                .TenantScrapRates.IgnoreQueryFilters()
                .Where(r => r.TenantId == tenant && r.Purity == purity)
                .ExecuteDeleteAsync();

        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(tenant));
        db.TenantScrapRates.Add(
            new TenantScrapRate
            {
                TenantId = tenant,
                Purity = purity,
                BuyFineness = pureFineness - 0.0200m,
                SellFineness = purity.GetFineness(),
                PureFineness = pureFineness,
            }
        );
        await db.SaveChangesAsync();
    }

    // The shape CurrencyRateSettingsTests saves with: the other four sheets empty.
    private static SaveValuationSettingsCommand WithCurrencySellMargin(decimal sellMargin) =>
        new([], [], [], [], [new CurrencyRateDto(SettlementUnit.USD, 0.20m, sellMargin)]);
}
