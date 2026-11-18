using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// A fiş for an invoice to point at — the row an invoice's foreign key needs, for a test whose business is the invoice
/// and not what was sold.
/// </summary>
internal static class FisSeed
{
    private const string DrawerName = "Fatura Kasası";

    /// <summary>
    /// A completed fiş with no lines, on a drawer of the tenant's made on first use and kept: a drawer's name is unique in
    /// a tenant, and the neighbours that clear drawers clear this one with theirs.
    /// </summary>
    /// <param name="tenantId">The tenant. It has to have its row in Tenants: a store belongs to one.</param>
    /// <returns>The fiş's id.</returns>
    public static async Task<int> BareAsync(
        SqlServerFixture fixture,
        int tenantId,
        string documentNo,
        DateTimeOffset at
    )
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(tenantId));

        var vault = await db.Vaults.FirstOrDefaultAsync(v => v.Name == DrawerName);
        if (vault is null)
        {
            var store = new Store { TenantId = tenantId, Name = "Fatura Şubesi" };
            db.Stores.Add(store);
            await db.SaveChangesAsync();

            vault = Vault.OpenDrawer(DrawerName, store.Id);
            vault.TenantId = tenantId;
            db.Vaults.Add(vault);
            await db.SaveChangesAsync();
        }

        var fis = SaleDocument.Complete(
            documentNo,
            // A drawer opened in a store, as this one was, names it.
            vault.StoreId
                ?? throw new InvalidOperationException("The test's drawer belongs to no store."),
            vault.Id,
            counterpartyId: null,
            DisplayCurrency.TRY,
            SaleKind.Gold,
            items: [],
            tenders: [],
            LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
            new SaleSeal(7_000m, PureGoldRateSource.Feed, null, 0m),
            new SaleDocumentContext(at, null, "Ayşe"),
            IdentificationStamps.Small
        );
        fis.TenantId = tenantId;
        db.SaleDocuments.Add(fis);
        await db.SaveChangesAsync();

        return fis.Id;
    }

    /// <summary>
    /// Takes the fişler back out, their invoices first — a fiş cannot be deleted from under one. Whoever seeds a fiş
    /// removes it: the neighbours on this server clear every tenant's drawers, and a drawer cannot go while a fiş rung
    /// on it stays.
    /// </summary>
    public static async Task RemoveAsync(SqlServerFixture fixture, IReadOnlyCollection<int> fisIds)
    {
        if (fisIds.Count == 0)
            return;

        await using var db = fixture.CreateContext();
        await db
            .Invoices.IgnoreQueryFilters()
            .Where(i => i.SaleDocumentId != null && fisIds.Contains(i.SaleDocumentId.Value))
            .ExecuteDeleteAsync();
        await db.SaleDocuments.IgnoreQueryFilters().Where(d => fisIds.Contains(d.Id)).ExecuteDeleteAsync();
    }
}
