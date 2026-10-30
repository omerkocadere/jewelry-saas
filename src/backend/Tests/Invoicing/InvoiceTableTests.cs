using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Infrastructure.Data.Configurations;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using static KuyumSmart.Tests.Invoicing.InvoicingTestData;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// What the invoices table itself refuses, whoever writes to it: a second invoice for one sale in one mode, a row that
/// names both an order and a fiş or neither, and a fiş deleted from under its invoice.
/// </summary>
/// <remarks>
/// <b>Against a real server</b>, because every rule here is the database's — a filtered unique index, a check
/// constraint, a foreign key — and no in-memory provider enforces any of them. They are the last line: the issuer claims
/// a row before it calls PayFlex precisely so that the index, not a read made a moment earlier, decides who invoices.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class InvoiceTableTests(SqlServerFixture fixture) : IAsyncLifetime
{
    /// <summary>
    /// A tenant that exists: the fişler's stores hang off a real tenant row, and which id the first one got depends on what ran
    /// before — a tenant added and rolled back by another class still moved the counter.
    /// </summary>
    private int _tenant;

    private int _fis;
    private int _otherFis;

    public async Task InitializeAsync()
    {
        await using (var db = fixture.CreateContext())
        {
            await db.Invoices.IgnoreQueryFilters().ExecuteDeleteAsync();
            await db.SaleDocuments.ExecuteDeleteAsync();

            if (!await db.Tenants.AnyAsync())
            {
                db.Tenants.Add(new Tenant { Name = "Goldman" });
                await db.SaveChangesAsync();
            }

            _tenant = await db.Tenants.OrderBy(t => t.Id).Select(t => t.Id).FirstAsync();
        }

        _fis = await FisSeed.BareAsync(fixture, _tenant, "2026-90001", Now);
        _otherFis = await FisSeed.BareAsync(fixture, _tenant, "2026-90002", Now);
    }

    /// <summary>
    /// The invoices and the fişler go with the test: every other seeder on this server deletes the fişler and drawers it
    /// finds, and neither can go while an invoice or a fiş still points at it.
    /// </summary>
    public async Task DisposeAsync()
    {
        await using (var db = fixture.CreateContext())
            await db.Invoices.IgnoreQueryFilters().ExecuteDeleteAsync();

        await FisSeed.RemoveAsync(fixture, [_fis, _otherFis]);
    }

    private static Invoice Claim(InvoiceSource source, InvoicingMode mode = InvoicingMode.Simulation) =>
        Invoice.Claim(
            source,
            mode,
            new InvoiceAttempt(
                InvoiceKind.EArchive,
                BuyerIsCompany: false,
                InvoiceOrigin.Manual,
                SpecialBasePlan.Create(TaxScheme.GoldSpecialBase, 10_000m, "TRY", 20m, 20m, []).Value,
                Seller,
                new ShippingCarrier(),
                PayFlexInstitutionId: null,
                Now
            )
        );

    private InvoiceSource TheFis => InvoiceSource.Sale(_tenant, _fis, "2026-90001");

    private InvoiceSource TheOtherFis => InvoiceSource.Sale(_tenant, _otherFis, "2026-90002");

    private InvoiceSource TheOrder => InvoiceSource.Order(_tenant, MarketplaceChannel.Ikas, "table-o-1", "1001");

    private async Task SaveAsync(params Invoice[] invoices)
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(_tenant));
        db.Invoices.AddRange(invoices);
        await db.SaveChangesAsync();
    }

    [RequiresDockerFact]
    public async Task EveryFis_HasItsOwnInvoice_InTheSameMode()
    {
        // Neither names an order: two rows with no order id are not "the same order".
        await SaveAsync(Claim(TheFis), Claim(TheOtherFis));

        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(_tenant));
        Assert.Equal(2, await db.Invoices.CountAsync(i => i.SaleDocumentId != null));
    }

    [RequiresDockerFact]
    public async Task AFis_HasOneInvoiceInAMode()
    {
        await SaveAsync(Claim(TheFis));

        await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(Claim(TheFis)));
    }

    [RequiresDockerFact]
    public async Task ADemoInvoice_NeverStandsInTheWayOfAnotherModes()
    {
        await SaveAsync(Claim(TheFis, InvoicingMode.Simulation));

        await SaveAsync(Claim(TheFis, InvoicingMode.PayFlexTest));

        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(_tenant));
        Assert.Equal(2, await db.Invoices.CountAsync(i => i.SaleDocumentId == _fis));
    }

    [RequiresDockerFact]
    public async Task AnOrder_StillHasOneInvoiceInAMode()
    {
        await SaveAsync(Claim(TheOrder));

        await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(Claim(TheOrder)));
    }

    [RequiresDockerFact]
    public async Task ARow_NeverNamesBothAnOrderAndAFis()
    {
        await SaveAsync(Claim(TheOrder));

        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(_tenant));
        var fis = _fis;
        var refused = await Assert.ThrowsAsync<SqlException>(() =>
            db.Database.ExecuteSqlAsync(
                $"UPDATE Invoices SET SaleDocumentId = {fis} WHERE ExternalOrderId = 'table-o-1'"
            )
        );

        Assert.Contains(InvoiceConfiguration.OneSourceConstraint, refused.Message);
    }

    [RequiresDockerFact]
    public async Task ARow_NeverNamesNeither()
    {
        await SaveAsync(Claim(TheFis));

        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(_tenant));
        var fis = _fis;
        var refused = await Assert.ThrowsAsync<SqlException>(() =>
            db.Database.ExecuteSqlAsync($"UPDATE Invoices SET SaleDocumentId = NULL WHERE SaleDocumentId = {fis}")
        );

        Assert.Contains(InvoiceConfiguration.OneSourceConstraint, refused.Message);
    }

    [RequiresDockerFact]
    public async Task AnInvoicedFis_IsNotDeletedFromUnderItsInvoice()
    {
        await SaveAsync(Claim(TheFis));

        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(_tenant));
        var fis = _fis;
        var refused = await Assert.ThrowsAsync<SqlException>(() =>
            db.SaleDocuments.Where(d => d.Id == fis).ExecuteDeleteAsync()
        );

        Assert.Contains(InvoiceConfiguration.SaleDocumentForeignKey, refused.Message);
    }
}
