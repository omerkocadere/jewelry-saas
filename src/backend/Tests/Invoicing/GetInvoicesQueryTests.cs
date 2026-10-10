using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Invoicing.GetInvoices;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using static KuyumSmart.Tests.Invoicing.InvoicingTestData;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// The owner's invoice list: one row for each sale, the shop's current mode's — read against a real server, because the
/// answer rests on a not-exists over the same table that the compiler does not check.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class GetInvoicesQueryTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private const int Tenant = 1;

    public async Task InitializeAsync()
    {
        await using var db = fixture.CreateContext();
        await db.Invoices.IgnoreQueryFilters().ExecuteDeleteAsync();

        // No settings row, so the shop invoices in the demo — the mode a shop that never opened the settings is in.
        await db.InvoicingSettings.IgnoreQueryFilters().Where(s => s.TenantId == Tenant).ExecuteDeleteAsync();

        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }
    }

    public async Task DisposeAsync()
    {
        await using var db = fixture.CreateContext();
        await db.Invoices.IgnoreQueryFilters().ExecuteDeleteAsync();
    }

    private static InvoiceSource Order(string id) => InvoiceSource.Order(Tenant, MarketplaceChannel.Ikas, id, id);

    private static Invoice Claim(string order, decimal total, InvoicingMode mode = InvoicingMode.Simulation, DateTimeOffset? at = null) =>
        Invoice.Claim(
            Order(order),
            mode,
            new InvoiceAttempt(
                InvoiceKind.EArchive,
                BuyerIsCompany: false,
                InvoiceOrigin.Manual,
                SpecialBasePlan.Create(TaxScheme.GoldSpecialBase, total, "TRY", 20m, 20m, []).Value,
                Seller,
                new ShippingCarrier(),
                PayFlexInstitutionId: null,
                at ?? Now
            )
        );

    private async Task SeedAsync(Invoice invoice, bool issue = true)
    {
        await using var db = fixture.CreateContext();
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync();

        if (!issue)
            return;

        if (invoice.Mode == InvoicingMode.Simulation)
            invoice.IssueAsDemo(Now, Now.Year);
        else
            invoice.MarkIssued(Now, "GIB2026000000001", viewUrl: null);

        await db.SaveChangesAsync();
    }

    private async Task<List<InvoiceListItemDto>> ReadAsync(GetInvoicesQuery? query = null)
    {
        await using var db = fixture.CreateContext();
        var handler = new GetInvoicesQueryHandler(db, new FakeCurrentUser());

        var page = (await handler.Handle(query ?? new GetInvoicesQuery(), CancellationToken.None)).Value;
        return [.. page.Items];
    }

    [RequiresDockerFact]
    public async Task TheNewestAttemptComesFirst()
    {
        await SeedAsync(Claim("o-old", 1_000m, at: Now.AddDays(-3)));
        await SeedAsync(Claim("o-new", 2_000m, at: Now));

        var rows = await ReadAsync();

        Assert.Equal(["o-new", "o-old"], rows.Select(r => r.SourceNumber));
    }

    [RequiresDockerFact]
    public async Task ASaleInvoicedInTheDemoAndThenForReal_IsOneRow_TheRealOne()
    {
        await SeedAsync(Claim("o-both", 10_000m));
        await SeedAsync(Claim("o-both", 10_250m, InvoicingMode.PayFlexLive));

        var rows = await ReadAsync();

        var row = Assert.Single(rows);
        Assert.Equal(InvoicingMode.PayFlexLive, row.Mode);
        Assert.Equal(10_250m, row.Total);
    }

    [RequiresDockerFact]
    public async Task AnotherModesInvoice_IsNotListedOnceTheShopHasLeftThatMode()
    {
        await SeedAsync(Claim("o-test", 10_000m, InvoicingMode.PayFlexTest));

        Assert.Empty(await ReadAsync());
    }

    [RequiresDockerFact]
    public async Task TheStatusAndTheSourceNarrowTheList()
    {
        await SeedAsync(Claim("o-issued", 1_000m));
        await SeedAsync(Claim("o-pending", 2_000m), issue: false);

        var pending = await ReadAsync(new GetInvoicesQuery { Status = InvoiceStatus.Pending });
        var fisler = await ReadAsync(new GetInvoicesQuery { Source = InvoiceSourceKind.SaleDocument });
        var orders = await ReadAsync(new GetInvoicesQuery { Source = InvoiceSourceKind.ChannelOrder });

        Assert.Equal(["o-pending"], pending.Select(r => r.SourceNumber));
        Assert.Empty(fisler);
        Assert.Equal(2, orders.Count);
    }

    [RequiresDockerFact]
    public async Task TheLastDayNamedIsInTheRange()
    {
        var evening = new DateTimeOffset(2026, 9, 29, 21, 30, 0, TimeSpan.Zero);
        await SeedAsync(Claim("o-evening", 1_000m, at: evening));
        await SeedAsync(Claim("o-next-day", 2_000m, at: evening.AddHours(4)));

        var rows = await ReadAsync(new GetInvoicesQuery { From = new DateOnly(2026, 9, 29), To = new DateOnly(2026, 9, 29) });

        Assert.Equal(["o-evening"], rows.Select(r => r.SourceNumber));
    }
}
