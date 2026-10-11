using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Application.Reports.GetTenantReport;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Reports;

/// <summary>
/// A piece was taken in on the UTC day its <c>Created</c> instant falls on, whatever offset it was stamped
/// with — the intake series' half of <see cref="SalesDayBoundaryTests"/>.
/// </summary>
/// <remarks>
/// <para><b>The panel sums this series over the sales report's own windows</b>, which are UTC days: the
/// "added stock" line under the period table. Bucketed on the stamped clock instead, a piece taken in at
/// half past one in the morning at +03:00 is on the 16th in this series and on the 15th to the window it is
/// summed over.</para>
///
/// <para>The app's own writes cannot show it — <c>AuditableEntityInterceptor</c> stamps <c>Created</c> in
/// UTC. A row that arrived any other way can: an import, a seed.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class IntakeDayBoundaryTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    private static readonly DateTimeOffset Now = new(2026, 9, 19, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Ten in the morning UTC on Tuesday the 15th.</summary>
    private static readonly DateTimeOffset MidMorning = new(2026, 9, 15, 10, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Half past one on the 16th by an Istanbul clock, which is 22:30 on the 15th in UTC: the same UTC
    /// day as <see cref="MidMorning"/>, on a different local date.
    /// </summary>
    private static readonly DateTimeOffset AfterLocalMidnight = new(2026, 9, 16, 1, 30, 0, TimeSpan.FromHours(3));

    private async Task<TenantReportDto> ReadAsync(params DateTimeOffset[] takenIn)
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

            db.Products.AddRange(
                takenIn.Select(
                    (at, index) =>
                        new Product
                        {
                            TenantId = Tenant,
                            StoreId = store.Id,
                            CategoryId = rings.Id,
                            Code = $"YUZ-{index:D4}",
                            State = ProductState.Active,
                            Created = at,
                            PricingMode = PricingMode.GramBased,
                            MetalType = MetalType.Gold,
                            Purity = Karat.Karat14,
                            GrossWeight = 2.00m,
                            NetWeight = 2.00m,
                            Workmanship = 0.272m,
                        }
                )
            );

            await db.SaveChangesAsync();
        }

        await using var context = fixture.CreateContext();
        var handler = new GetTenantReportQueryHandler(context, new FixedTimeProvider(Now));

        return (await handler.Handle(new GetTenantReportQuery(), CancellationToken.None)).Value;
    }

    [RequiresDockerFact]
    public async Task APieceStampedPastLocalMidnight_WasTakenInOnTheUtcDayItsInstantFallsOn()
    {
        var report = await ReadAsync(MidMorning, AfterLocalMidnight);

        // One UTC day, two pieces. Read off the stamped clock, the second was a day of its own — the 16th.
        var day = Assert.Single(report.DailyAdded);
        Assert.Equal(new DateOnly(2026, 9, 15), day.Date);
        Assert.Equal(2, day.ProductCount);
    }
}
