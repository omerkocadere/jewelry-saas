using KuyumSmart.Application.VaultCounts.Close;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// Closing a count records what was found and moves nothing.
/// </summary>
/// <remarks>
/// <para><b>Against a real server</b>, because the claim is about what the close does <i>not</i>
/// write — a movement, a balance change — and only the tables themselves can say so.</para>
///
/// <para>One drawer holding 30 g of 22-ayar hurda and ₺5.000. The hurda is counted at 28; the
/// lira are not counted at all.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class VaultCountCloseTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    private static readonly ValuableRef Scrap22 = ValuableRef.ScrapGold(Karat.Karat22);
    private static readonly ValuableRef Lira = ValuableRef.Cash(SettlementUnit.TRY);

    private static readonly DateTimeOffset Morning = new(2026, 9, 17, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Seeds the drawer, its opening balances and an open sheet; returns the sheet's id.</summary>
    private async Task<int> SeedAsync()
    {
        await using var db = fixture.CreateContext();

        await ClearAsync(db);
        await db.VaultBalances.ExecuteDeleteAsync();
        await db.SaleDocuments.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
        await db.Vaults.ExecuteDeleteAsync();
        await db.Stores.ExecuteDeleteAsync();

        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        var store = new Store { TenantId = Tenant, Name = "Avcılar" };
        db.Stores.Add(store);
        await db.SaveChangesAsync();

        var vault = Vault.OpenDrawer("Kasa", store.Id);
        vault.TenantId = Tenant;
        db.Vaults.Add(vault);
        await db.SaveChangesAsync();

        foreach (var (asset, quantity) in new[] { (Scrap22, 30m), (Lira, 5_000m) })
        {
            var opening = VaultMovement.Create(
                vault.Id,
                asset,
                quantity,
                VaultMovementType.OpeningBalance,
                new VaultMovementContext(Morning.AddDays(-1), null, "Ayşe")
            );
            opening.TenantId = Tenant;

            var balance = VaultBalance.Open(vault.Id, asset);
            balance.TenantId = Tenant;
            Assert.True(balance.TryApply(opening));

            db.VaultMovements.Add(opening);
            db.VaultBalances.Add(balance);
        }

        var hurda = VaultCountLine.Open(Scrap22, 30m);
        hurda.Record(28m);

        var sheet = VaultCount.Open(vault.Id, Morning, notes: null, [hurda, VaultCountLine.Open(Lira, 5_000m)]);
        sheet.TenantId = Tenant;
        foreach (var line in sheet.Lines)
            line.TenantId = Tenant;

        db.VaultCounts.Add(sheet);
        await db.SaveChangesAsync();

        return sheet.Id;
    }

    /// <summary>Clears what this class seeds that its neighbours do not clear themselves.</summary>
    /// <remarks>
    /// After the test as well as before it: a drawer with a sheet or a history cannot be deleted, and
    /// the neighbours on this container clear drawers without clearing either first.
    /// </remarks>
    private static async Task ClearAsync(DbContext db)
    {
        await db.Set<VaultCount>().ExecuteDeleteAsync();
        await db.Set<VaultMovement>().ExecuteDeleteAsync();
    }

    [RequiresDockerFact]
    public async Task ClosingASheet_RecordsTheDifference_AndMovesNothing()
    {
        var countId = await SeedAsync();

        try
        {
            var user = new FakeCurrentUser();

            await using (var context = fixture.CreateContext(user))
            {
                var handler = new CloseVaultCountCommandHandler(
                    context,
                    user,
                    new FixedTimeProvider(Morning.AddHours(1))
                );

                var result = await handler.Handle(new CloseVaultCountCommand(countId), CancellationToken.None);

                Assert.True(result.IsSuccess);
            }

            await using var db = fixture.CreateContext();

            var sheet = await db.VaultCounts.Include(c => c.Lines).SingleAsync(c => c.Id == countId);
            Assert.Equal(VaultCountStatus.Closed, sheet.Status);

            // The finding: two grams short on the counted line, nothing on the one nobody looked at.
            Assert.Equal(-2m, sheet.Lines.Single(l => l.Asset == Scrap22).Difference);
            Assert.Null(sheet.Lines.Single(l => l.Asset == Lira).Difference);

            // And nothing else: the two opening rows are the whole history, and the drawer still holds
            // what the book said. Correcting the shortage is the admin's call.
            Assert.Equal(2, await db.VaultMovements.CountAsync());

            var balances = await db.VaultBalances.ToListAsync();
            Assert.Equal(30m, balances.Single(b => b.Asset == Scrap22).Quantity);
            Assert.Equal(5_000m, balances.Single(b => b.Asset == Lira).Quantity);
        }
        finally
        {
            await using var db = fixture.CreateContext();
            await ClearAsync(db);
        }
    }
}
