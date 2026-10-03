using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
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
    private const int Tenant = 1;

    private const string DrawerName = "Fatura Kasası";

    private int _fis;
    private int _otherFis;

    public async Task InitializeAsync()
    {
        await using var db = fixture.CreateContext();

        await db.Invoices.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.SaleDocuments.ExecuteDeleteAsync();

        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        // The drawer the fişler hang off is made once and kept: a drawer's name is unique in a shop, and the neighbours
        // that clear drawers clear this one with theirs.
        var vault = await db.Vaults.FirstOrDefaultAsync(v => v.Name == DrawerName);
        if (vault is null)
        {
            var store = new Store { TenantId = Tenant, Name = "Fatura Şubesi" };
            db.Stores.Add(store);
            await db.SaveChangesAsync();

            vault = Vault.OpenDrawer(DrawerName, store.Id);
            vault.TenantId = Tenant;
            db.Vaults.Add(vault);
            await db.SaveChangesAsync();
        }

        var fis = Fis("2026-90001", vault.StoreId!.Value, vault.Id);
        var otherFis = Fis("2026-90002", vault.StoreId!.Value, vault.Id);
        db.SaleDocuments.AddRange(fis, otherFis);
        await db.SaveChangesAsync();

        (_fis, _otherFis) = (fis.Id, otherFis.Id);
    }

    /// <summary>
    /// The invoices go with the test: every other seeder on this server deletes the fişler it finds, and a fiş with an
    /// invoice on it cannot be deleted.
    /// </summary>
    public async Task DisposeAsync()
    {
        await using var db = fixture.CreateContext();
        await db.Invoices.IgnoreQueryFilters().ExecuteDeleteAsync();
    }

    /// <summary>A fiş as the table needs it — a row to point at; what was sold on it is not this test's business.</summary>
    private static SaleDocument Fis(string no, int storeId, int vaultId)
    {
        var fis = SaleDocument.Complete(
            no,
            storeId,
            vaultId,
            customerId: null,
            DisplayCurrency.TRY,
            SaleKind.Gold,
            items: [],
            tenders: [],
            LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
            new SaleSeal(7_000m, PureGoldRateSource.Feed, null, 0m),
            new SaleDocumentContext(Now, null, "Ayşe")
        );
        fis.TenantId = Tenant;
        return fis;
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

    private InvoiceSource TheFis => InvoiceSource.Sale(Tenant, _fis, "2026-90001");

    private InvoiceSource TheOtherFis => InvoiceSource.Sale(Tenant, _otherFis, "2026-90002");

    private static InvoiceSource TheOrder => InvoiceSource.Order(Tenant, MarketplaceChannel.Ikas, "table-o-1", "1001");

    private async Task SaveAsync(params Invoice[] invoices)
    {
        await using var db = fixture.CreateContext();
        db.Invoices.AddRange(invoices);
        await db.SaveChangesAsync();
    }

    [RequiresDockerFact]
    public async Task EveryFis_HasItsOwnInvoice_InTheSameMode()
    {
        // Neither names an order: two rows with no order id are not "the same order".
        await SaveAsync(Claim(TheFis), Claim(TheOtherFis));

        await using var db = fixture.CreateContext();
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

        await using var db = fixture.CreateContext();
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

        await using var db = fixture.CreateContext();
        var fis = _fis;
        var refused = await Assert.ThrowsAsync<SqlException>(() =>
            db.Database.ExecuteSqlAsync($"UPDATE Invoices SET SaleDocumentId = {fis} WHERE ExternalOrderId = 'table-o-1'")
        );

        Assert.Contains(InvoiceConfiguration.OneSourceConstraint, refused.Message);
    }

    [RequiresDockerFact]
    public async Task ARow_NeverNamesNeither()
    {
        await SaveAsync(Claim(TheFis));

        await using var db = fixture.CreateContext();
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

        await using var db = fixture.CreateContext();
        var fis = _fis;
        var refused = await Assert.ThrowsAsync<SqlException>(() => db.SaleDocuments.Where(d => d.Id == fis).ExecuteDeleteAsync());

        Assert.Contains(InvoiceConfiguration.SaleDocumentForeignKey, refused.Message);
    }
}
