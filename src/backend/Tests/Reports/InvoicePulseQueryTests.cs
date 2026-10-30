using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Application.Reports.GetInvoicePulse;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using static KuyumSmart.Tests.Invoicing.InvoicingTestData;

namespace KuyumSmart.Tests.Reports;

/// <summary>
/// What the dashboard says the tenant invoiced today, this week and this month: issued invoices only, one a sale, cut
/// on the windows the sales figures beside it are cut on.
/// </summary>
/// <remarks>
/// <b>Against a real server</b>, because the whole answer is one grouped read — three conditional sums, a
/// not-exists against the same table and a semi-join to the fişler — and none of it is checked by the compiler.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class InvoicePulseQueryTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private const int Tenant = 1;

    /// <summary>Thursday 1 October 2026, noon: the week opened on Monday the 28th, the month this morning.</summary>
    private static readonly DateTimeOffset Today = Now;

    private static readonly DateTimeOffset Tuesday = new(2026, 9, 29, 10, 0, 0, TimeSpan.Zero);

    /// <summary>Before the week and the month both — in none of the three periods.</summary>
    private static readonly DateTimeOffset LastWeek = new(2026, 9, 24, 10, 0, 0, TimeSpan.Zero);

    private int _fis;

    public async Task InitializeAsync()
    {
        await using (var db = fixture.CreateContext())
        {
            await db.Invoices.IgnoreQueryFilters().ExecuteDeleteAsync();

            // No settings row, so the tenant invoices in the demo — the mode a tenant that never opened the
            // settings is in.
            await db.InvoicingSettings.IgnoreQueryFilters().Where(s => s.TenantId == Tenant).ExecuteDeleteAsync();

            if (!await db.Tenants.AnyAsync())
            {
                db.Tenants.Add(new Tenant { Name = "Goldman" });
                await db.SaveChangesAsync();
            }
        }

        _fis = await FisSeed.BareAsync(fixture, Tenant, "2026-91001", Today);
    }

    public async Task DisposeAsync()
    {
        await using (var db = fixture.CreateContext())
            await db.Invoices.IgnoreQueryFilters().ExecuteDeleteAsync();

        await FisSeed.RemoveAsync(fixture, [_fis]);
    }

    private static InvoiceSource Order(string id) => InvoiceSource.Order(Tenant, MarketplaceChannel.Ikas, id, id);

    private InvoiceSource TheFis => InvoiceSource.Sale(Tenant, _fis, "2026-91001");

    private static Invoice Claim(InvoiceSource source, decimal total, InvoicingMode mode = InvoicingMode.Simulation) =>
        Invoice.Claim(
            source,
            mode,
            new InvoiceAttempt(
                InvoiceKind.EArchive,
                BuyerIsCompany: false,
                InvoiceOrigin.Manual,
                SpecialBasePlan.Create(TaxScheme.GoldSpecialBase, total, "TRY", 20m, 20m, []).Value,
                Seller,
                new ShippingCarrier(),
                PayFlexInstitutionId: null,
                Now
            )
        );

    /// <summary>Saves a claim and, when <paramref name="issuedAt"/> is given, issues it — the demo numbers from the saved row.</summary>
    private async Task SeedAsync(Invoice invoice, DateTimeOffset? issuedAt)
    {
        await using var db = fixture.CreateContext();
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync();

        if (issuedAt is not { } at)
            return;

        if (invoice.Mode == InvoicingMode.Simulation)
            invoice.IssueAsDemo(at, at.Year);
        else
            invoice.MarkIssued(at, "GIB2026000000001", viewUrl: null);

        await db.SaveChangesAsync();
    }

    private async Task<InvoicePulseDto> ReadAsync(int? storeId = null, DateOnly? asOf = null)
    {
        await using var db = fixture.CreateContext();
        var handler = new GetInvoicePulseQueryHandler(db, new FakeCurrentUser(), new FixedTimeProvider(Today));

        return (await handler.Handle(new GetInvoicePulseQuery(storeId, asOf), CancellationToken.None)).Value;
    }

    [RequiresDockerFact]
    public async Task EachPeriod_HoldsTheInvoicesIssuedSinceItOpened()
    {
        await SeedAsync(Claim(Order("o-today"), 10_000m), Today);
        await SeedAsync(Claim(Order("o-tuesday"), 4_500.50m), Tuesday);
        await SeedAsync(Claim(Order("o-last-week"), 99_000m), LastWeek);

        var pulse = await ReadAsync();

        Assert.Equal(InvoicingMode.Simulation, pulse.Mode);

        Assert.Equal(1, pulse.Day.IssuedCount);
        Assert.Equal(10_000m, pulse.Day.IssuedTotal);

        // Tuesday is this week and last month: the week reaches back past the first, the month does not.
        Assert.Equal(2, pulse.Week.IssuedCount);
        Assert.Equal(14_500.50m, pulse.Week.IssuedTotal);

        Assert.Equal(1, pulse.Month.IssuedCount);
        Assert.Equal(10_000m, pulse.Month.IssuedTotal);
    }

    [RequiresDockerFact]
    public async Task AnInvoiceNotYetIssued_IsNotAnInvoiceYet()
    {
        await SeedAsync(Claim(Order("o-issued"), 10_000m), Today);
        await SeedAsync(Claim(Order("o-pending"), 7_000m), issuedAt: null);

        var pulse = await ReadAsync();

        Assert.Equal(1, pulse.Month.IssuedCount);
        Assert.Equal(10_000m, pulse.Month.IssuedTotal);
    }

    [RequiresDockerFact]
    public async Task ASaleInvoicedInTheDemoAndThenForReal_IsOneInvoice_TheRealOne()
    {
        // The tenant is back in the demo. Both rows stand for it — its own mode's, and the real one that is
        // a legal document whatever it switches to — and the sale still has one invoice.
        await SeedAsync(Claim(Order("o-both"), 10_000m), Today);
        await SeedAsync(Claim(Order("o-both"), 10_250m, InvoicingMode.PayFlexLive), Today);

        var pulse = await ReadAsync();

        Assert.Equal(1, pulse.Day.IssuedCount);
        Assert.Equal(10_250m, pulse.Day.IssuedTotal);
    }

    [RequiresDockerFact]
    public async Task AnotherModesInvoice_IsNothingOnceTheTenantHasLeftThatMode()
    {
        await SeedAsync(Claim(Order("o-test"), 10_000m, InvoicingMode.PayFlexTest), Today);

        var pulse = await ReadAsync();

        Assert.Equal(0, pulse.Day.IssuedCount);
        Assert.Equal(0m, pulse.Day.IssuedTotal);
    }

    [RequiresDockerFact]
    public async Task NarrowedToAStore_OnlyThatStoresFislerCount()
    {
        await SeedAsync(Claim(TheFis, 6_000m), Today);
        await SeedAsync(Claim(Order("o-online"), 10_000m), Today);

        int storeId;
        await using (var db = fixture.CreateContext())
            storeId = await db.SaleDocuments.Where(d => d.Id == _fis).Select(d => d.StoreId).SingleAsync();

        var whole = await ReadAsync();
        var store = await ReadAsync(storeId);
        var elsewhere = await ReadAsync(storeId + 1_000_000);

        Assert.Equal(2, whole.Day.IssuedCount);

        // An online order belongs to no store, so it is in no store's figure.
        Assert.Equal(1, store.Day.IssuedCount);
        Assert.Equal(6_000m, store.Day.IssuedTotal);

        Assert.Equal(0, elsewhere.Day.IssuedCount);
    }

    [RequiresDockerFact]
    public async Task ATenantThatIssuedNothing_ReadsNoughtInEveryPeriod()
    {
        var pulse = await ReadAsync();

        Assert.Equal(0, pulse.Day.IssuedCount);
        Assert.Equal(0m, pulse.Week.IssuedTotal);
        Assert.Equal(0, pulse.Month.IssuedCount);
    }

    [RequiresDockerFact]
    public async Task ReadAsOfADay_ThePeriodsAreThatDays_AndNothingIssuedAfterItCounts()
    {
        await SeedAsync(Claim(Order("o-today"), 10_000m), Today);
        await SeedAsync(Claim(Order("o-tuesday"), 4_500.50m), Tuesday);
        await SeedAsync(Claim(Order("o-last-week"), 99_000m), LastWeek);

        // As of Tuesday the 29th: its day and its week (opened Monday the 28th) hold Tuesday's invoice;
        // its month is September, which also holds the one from the 24th. Thursday's had not been
        // issued yet.
        var pulse = await ReadAsync(asOf: DateOnly.FromDateTime(Tuesday.UtcDateTime));

        Assert.Equal(1, pulse.Day.IssuedCount);
        Assert.Equal(4_500.50m, pulse.Day.IssuedTotal);
        Assert.Equal(1, pulse.Week.IssuedCount);
        Assert.Equal(2, pulse.Month.IssuedCount);
        Assert.Equal(103_500.50m, pulse.Month.IssuedTotal);
    }
}
