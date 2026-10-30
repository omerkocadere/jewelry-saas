using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// A tenant on tenant 1 with one drawer and no history — what the hand-typed entry tests type into.
/// </summary>
/// <remarks>
/// One copy for <c>RecordVaultMovementTests</c> and <c>CancelVaultEntryTests</c>: the second copy had
/// already dropped the id reseed, on exactly the tests that hand a transaction id to a handler.
/// </remarks>
internal static class EmptyDrawer
{
    public const int Tenant = 1;

    /// <summary>Clears every drawer and the tenant's rows around them, then opens one drawer; its id.</summary>
    public static async Task<int> SeedAsync(SqlServerFixture fixture)
    {
        await ClearAsync(fixture);

        await using var db = fixture.CreateContext();

        await db.VaultBalances.ExecuteDeleteAsync();
        // A fiş's invoice holds the fiş in place: it goes first, whichever test left it.
        await db.Invoices.IgnoreQueryFilters().Where(i => i.SaleDocumentId != null).ExecuteDeleteAsync();
        await db.SaleDocuments.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
        await db.Vaults.ExecuteDeleteAsync();
        await db.PriceScreens.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Stores.ExecuteDeleteAsync();

        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        var store = new Store { TenantId = Tenant, Name = "Avcılar" };
        db.Stores.Add(store);
        await db.SaveChangesAsync();

        var kasa = Vault.OpenDrawer("Kasa", store.Id);
        kasa.TenantId = Tenant;
        db.Vaults.Add(kasa);
        await db.SaveChangesAsync();

        // Transaction ids well ahead of movement ids, so the two can never be mistaken for each other.
        await db.Database.ExecuteSqlRawAsync(
            """
            DECLARE @reseed nvarchar(200) = N'DBCC CHECKIDENT (''VaultTransactions'', RESEED, '
                + CAST(CAST(IDENT_CURRENT('VaultMovements') AS bigint) + 1000 AS nvarchar(20)) + N') WITH NO_INFOMSGS';
            EXEC (@reseed);
            """
        );

        return kasa.Id;
    }

    /// <summary>A drawer with history — or a count — cannot be deleted: before the test and after it.</summary>
    public static async Task ClearAsync(SqlServerFixture fixture)
    {
        await using var db = fixture.CreateContext();

        await db.VaultCounts.ExecuteDeleteAsync();
        await db.VaultMovements.ExecuteDeleteAsync();
        await db.VaultTransactions.ExecuteDeleteAsync();
    }

    public static ValuableLineInput Cash(SettlementUnit currency, decimal quantity) =>
        new(ValuableKind.Cash, currency, Purity: null, GoldCoinId: null, quantity);
}
