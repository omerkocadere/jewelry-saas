using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Application.Reports.GetSalesReport;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Reports;

/// <summary>
/// A sale belongs to the UTC day its instant falls on, whatever offset it was stamped with — in the
/// daily series, the monthly buckets and the hour-of-day rhythm alike.
/// </summary>
/// <remarks>
/// <para><b>The report cuts its periods on UTC midnights and has to bucket on UTC days, or its own figures
/// disagree.</b> A fiş's <c>OccurredAt</c> is a <c>DateTimeOffset</c> — and may arrive stamped with the
/// till's own offset — and SQL's <c>DATEPART</c> reads the parts of the clock the row was stamped with:
/// half past one in the morning at +03:00 on the 16th is the 16th to <c>DATEPART</c> and 22:30 on the 15th
/// to every <c>OccurredAt &gt;= @dayStart</c> comparison beside it. So the daily series counted that sale
/// on one day and the period lists counted it on another — a day whose table said nine pieces over a list
/// that named six.</para>
///
/// <para><b>Against a real server</b>, because the whole question is what SQL Server makes of a
/// <c>datetimeoffset</c>; no in-memory provider has an opinion.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class SalesDayBoundaryTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    private static readonly DateTimeOffset Now = new(2026, 9, 19, 9, 0, 0, TimeSpan.Zero);

    private static readonly TimeSpan Istanbul = TimeSpan.FromHours(3);

    /// <summary>Ten in the morning UTC on Tuesday the 15th — an ordinary sale, stamped in UTC.</summary>
    private static readonly DateTimeOffset MidMorning = new(2026, 9, 15, 10, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Half past one on the 16th by an Istanbul clock, which is 22:30 on the 15th in UTC: the same UTC
    /// day as <see cref="MidMorning"/>, on a different local date.
    /// </summary>
    private static readonly DateTimeOffset AfterLocalMidnight = new(2026, 9, 16, 1, 30, 0, Istanbul);

    /// <summary>
    /// One in the morning on the first of September by an Istanbul clock — 22:00 on the 31st of August in
    /// UTC, so August's sale.
    /// </summary>
    private static readonly DateTimeOffset AfterLocalMonthEnd = new(2026, 9, 1, 1, 0, 0, Istanbul);

    private async Task<SalesReportDto> ReadAsync(params DateTimeOffset[] soldAt)
    {
        await using (var db = fixture.CreateContext())
        {
            // Each test owns the tables it reads — parent-last, as its neighbours on this server do.
            await db.SaleDocuments.ExecuteDeleteAsync();
            await db.Products.ExecuteDeleteAsync();
            await db.VaultBalances.ExecuteDeleteAsync();
            await db.VaultMovements.ExecuteDeleteAsync();
            await db.VaultTransactions.ExecuteDeleteAsync();
            await db.Vaults.ExecuteDeleteAsync();
            await db.Categories.ExecuteDeleteAsync();
            await db.PriceScreens.IgnoreQueryFilters().ExecuteDeleteAsync();
            await db.Stores.ExecuteDeleteAsync();

            if (!await db.Tenants.AnyAsync())
            {
                db.Tenants.Add(new Tenant { Name = "Goldman" });
                await db.SaveChangesAsync();
            }

            var store = new Store { TenantId = Tenant, Name = "Avcılar" };
            var rings = new Category { Code = "YUZ", Name = "Yüzük" };
            db.Stores.Add(store);
            db.Categories.Add(rings);
            await db.SaveChangesAsync();

            var vault = Vault.OpenDrawer("Kasa", store.Id);
            vault.TenantId = Tenant;
            db.Vaults.Add(vault);

            List<(Product Ring, DateTimeOffset At)> sold =
            [
                .. soldAt.Select(
                    (at, index) =>
                        (
                            new Product
                            {
                                TenantId = Tenant,
                                StoreId = store.Id,
                                CategoryId = rings.Id,
                                Code = $"YUZ-{index:D4}",
                                Created = Now.AddDays(-60),
                                PricingMode = PricingMode.GramBased,
                                MetalType = MetalType.Gold,
                                Purity = Karat.Karat14,
                                GrossWeight = 2.00m,
                                NetWeight = 2.00m,
                                Workmanship = 0.272m,
                            },
                            at
                        )
                ),
            ];

            db.Products.AddRange(sold.Select(x => x.Ring));
            await db.SaveChangesAsync();

            // One fiş a ring, each stamped with the clock under test — offset and all.
            foreach (var (ring, at) in sold)
            {
                var fis = SaleDocument.Complete(
                    $"2026-{ring.Id:D5}",
                    store.Id,
                    vault.Id,
                    counterpartyId: null,
                    DisplayCurrency.TRY,
                    SaleKind.Gold,
                    [SaleDocumentItem.ForProduct(ring, 12_000m, 1.170m, 1.714m)],
                    [FisLines.Taken(12_000m)],
                    LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
                    new SaleSeal(7_000m, PureGoldRateSource.Feed, null, 0m),
                    new SaleDocumentContext(at, null, "Ayşe"),
                    IdentificationStamps.Small
                );

                fis.TenantId = Tenant;
                db.SaleDocuments.Add(fis);
            }

            await db.SaveChangesAsync();
        }

        await using var context = fixture.CreateContext();
        var handler = new GetSalesReportQueryHandler(
            context,
            new FakeCurrentUser(),
            SeededGoldCoinCatalog.Over(context),
            new FixedTimeProvider(Now)
        );

        return (await handler.Handle(new GetSalesReportQuery(), CancellationToken.None)).Value;
    }

    [RequiresDockerFact]
    public async Task ASaleStampedPastLocalMidnight_IsOnTheUtcDayItsInstantFallsOn()
    {
        var report = await ReadAsync(MidMorning, AfterLocalMidnight);

        // One UTC day, two sales. Read off the stamped clock, the second was a day of its own — the 16th.
        var day = Assert.Single(report.Daily);
        Assert.Equal(new DateOnly(2026, 9, 15), day.Date);
        Assert.Equal(2, day.SaleCount);
        Assert.Equal(24_000m, day.Revenue);
    }

    [RequiresDockerFact]
    public async Task TheDailySeriesAndThePeriodLists_CountTheSameDay()
    {
        // As of the 15th: the series is bucketed, the lists are cut on that day's UTC midnights. Both are
        // the same two sales, or the table over the lists says one number and the lists another.
        await ReadAsync(MidMorning, AfterLocalMidnight);

        await using var context = fixture.CreateContext();
        var handler = new GetSalesReportQueryHandler(
            context,
            new FakeCurrentUser(),
            SeededGoldCoinCatalog.Over(context),
            new FixedTimeProvider(Now)
        );
        var report = (
            await handler.Handle(new GetSalesReportQuery(AsOf: new DateOnly(2026, 9, 15)), CancellationToken.None)
        ).Value;

        Assert.Equal(2, Assert.Single(report.Daily).SaleCount);
        Assert.Equal(2, report.PeriodBreakdown.ByCategory.Sum(c => c.Day.SaleCount));
    }

    [RequiresDockerFact]
    public async Task ASaleStampedPastTheLocalMonthEnd_IsInTheUtcMonthItsInstantFallsIn()
    {
        var report = await ReadAsync(MidMorning, AfterLocalMonthEnd);

        var august = Assert.Single(report.Monthly, m => m is { Year: 2026, Month: 8 });
        var september = Assert.Single(report.Monthly, m => m is { Year: 2026, Month: 9 });

        Assert.Equal(1, august.SaleCount);
        Assert.Equal(1, september.SaleCount);

        // The cross-tabs are bucketed by the same month, so each category row agrees with the headline.
        var rings = Assert.Single(report.ByCategory);
        Assert.Equal(august.SaleCount, rings.MonthlySaleCounts[report.Monthly.IndexOf(august)]);
        Assert.Equal(september.SaleCount, rings.MonthlySaleCounts[report.Monthly.IndexOf(september)]);
    }

    [RequiresDockerFact]
    public async Task TheHourOfDay_IsTheUtcHour()
    {
        var report = await ReadAsync(MidMorning, AfterLocalMidnight);

        // Ten o'clock, and half past ten at night — not half past one in the morning.
        Assert.Equal([10, 22], report.Hourly.Select(h => h.Hour));
    }
}
