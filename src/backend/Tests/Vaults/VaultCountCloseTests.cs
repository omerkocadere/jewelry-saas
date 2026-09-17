using KuyumSmart.Application.Vaults.Common;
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
/// Closing a count records what was found and moves nothing — and the drawer holds still while it does.
/// </summary>
/// <remarks>
/// <para><b>Against a real server</b>, because both claims are about what happens in the tables: what
/// the close does <i>not</i> write, and what a sale arriving mid-close has to wait for.</para>
///
/// <para>One drawer holding 30 g of 22-ayar hurda, ₺5.000 and $200. The hurda is counted at 28, the lira
/// at 5.000; the dollars are not counted at all.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class VaultCountCloseTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    private static readonly ValuableRef Scrap22 = ValuableRef.ScrapGold(Karat.Karat22);
    private static readonly ValuableRef Lira = ValuableRef.Cash(SettlementUnit.TRY);
    private static readonly ValuableRef Dollar = ValuableRef.Cash(SettlementUnit.USD);

    private static readonly DateTimeOffset Morning = new(2026, 9, 17, 9, 0, 0, TimeSpan.Zero);

    private sealed record Sheet(int VaultId, int CountId);

    /// <summary>Seeds the drawer, its opening balances and an open sheet.</summary>
    private async Task<Sheet> SeedAsync()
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

        foreach (var (asset, quantity) in new[] { (Scrap22, 30m), (Lira, 5_000m), (Dollar, 200m) })
        {
            var opening = VaultMovement.Create(
                vault.Id,
                asset,
                quantity,
                VaultMovementType.OpeningBalance,
                new VaultMovementContext(Morning.AddDays(-1), null, "Ayşe")
            );

            var balance = VaultBalance.Open(vault.Id, asset);
            Assert.True(balance.TryApply(opening));

            db.VaultMovements.Add(opening);
            db.VaultBalances.Add(balance);
        }

        var hurda = VaultCountLine.Open(Scrap22, 30m);
        hurda.Record(28m);

        var lira = VaultCountLine.Open(Lira, 5_000m);
        lira.Record(5_000m);

        var sheet = VaultCount.Open(vault.Id, Morning, notes: null, [hurda, lira, VaultCountLine.Open(Dollar, 200m)]);

        db.VaultCounts.Add(sheet);
        await db.SaveChangesAsync();

        return new Sheet(vault.Id, sheet.Id);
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

    private async Task CloseAsync(int countId, TimeProvider clock)
    {
        var user = new FakeCurrentUser();
        await using var context = fixture.CreateContext(user);

        var handler = new CloseVaultCountCommandHandler(context, user, clock);
        var result = await handler.Handle(new CloseVaultCountCommand(countId), CancellationToken.None);

        Assert.True(result.IsSuccess);
    }

    [RequiresDockerFact]
    public async Task ClosingASheet_RecordsTheDifference_AndMovesNothing()
    {
        var sheet = await SeedAsync();

        try
        {
            await CloseAsync(sheet.CountId, new FixedTimeProvider(Morning.AddHours(1)));

            await using var db = fixture.CreateContext();

            var count = await db.VaultCounts.Include(c => c.Lines).SingleAsync(c => c.Id == sheet.CountId);
            Assert.Equal(VaultCountStatus.Closed, count.Status);

            // The finding: two grams short, the lira even — a zero, which is a finding too — and nothing
            // on the line nobody looked at.
            Assert.Equal(-2m, count.Lines.Single(l => l.Asset == Scrap22).Difference);
            Assert.Equal(0m, count.Lines.Single(l => l.Asset == Lira).Difference);
            Assert.Null(count.Lines.Single(l => l.Asset == Dollar).Difference);

            // And nothing else: the three opening rows are the whole history, and the drawer still holds
            // what the book said. Correcting the shortage is the admin's call.
            Assert.Equal(3, await db.VaultMovements.CountAsync());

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

    /// <summary>
    /// A payout rung up while the sheet is closing waits for it, so the sheet is measured against one
    /// drawer rather than half of two.
    /// </summary>
    /// <remarks>
    /// <para>The clock is the seam: the close reads it once, straight after it has read the balances, so
    /// the payout is started from inside that read — the exact gap a busy counter could land in. It is
    /// given three quarters of a second to finish on its own and must not; without the lock it
    /// commits in a few milliseconds and the sheet goes on to save differences against a balance that
    /// has already changed.</para>
    ///
    /// <para>Once the sheet is saved the payout goes through, against the balance the close never
    /// touched: nobody is refused, and the lira line still reads even, because at the close it was.</para>
    /// </remarks>
    [RequiresDockerFact]
    public async Task APayoutDuringTheClose_WaitsForTheSheet()
    {
        var sheet = await SeedAsync();

        try
        {
            Task? payout = null;

            var clock = new ClockThatLetsASellerIn(
                Morning.AddHours(1),
                () =>
                {
                    payout = PayOutAsync(sheet.VaultId, 1_000m);

                    Assert.False(
                        payout.Wait(TimeSpan.FromMilliseconds(750)),
                        "The payout landed while the sheet was closing: the counted balances were not held."
                    );
                }
            );

            await CloseAsync(sheet.CountId, clock);

            Assert.NotNull(payout);
            await payout;

            await using var db = fixture.CreateContext();

            var count = await db.VaultCounts.Include(c => c.Lines).SingleAsync(c => c.Id == sheet.CountId);
            Assert.Equal(0m, count.Lines.Single(l => l.Asset == Lira).Difference);

            var lira = await db.VaultBalances.SingleAsync(b =>
                b.VaultId == sheet.VaultId && b.Currency == SettlementUnit.TRY
            );
            Assert.Equal(4_000m, lira.Quantity);
        }
        finally
        {
            await using var db = fixture.CreateContext();
            await ClearAsync(db);
        }
    }

    /// <summary>A seller at the same drawer paying out cash, through the drawer's single writer.</summary>
    private async Task PayOutAsync(int vaultId, decimal amount)
    {
        await using var context = fixture.CreateContext();

        await context.VaultBalances.Where(b => b.VaultId == vaultId).LoadAsync();

        var withdrawal = VaultMovement.Create(
            vaultId,
            Lira,
            amount,
            VaultMovementType.Withdrawal,
            new VaultMovementContext(Morning.AddHours(1), null, "Mehmet")
        );

        var posted = await new VaultPosting(context).ApplyAsync(withdrawal, CancellationToken.None);
        Assert.True(posted.IsSuccess);

        await context.SaveChangesAsync();
    }

    /// <summary>
    /// A clock stopped at one instant that runs <paramref name="onFirstRead"/> the first time it is read.
    /// </summary>
    private sealed class ClockThatLetsASellerIn(DateTimeOffset now, Action onFirstRead) : TimeProvider
    {
        private bool _read;

        public override DateTimeOffset GetUtcNow()
        {
            if (!_read)
            {
                _read = true;
                onFirstRead();
            }

            return now;
        }
    }
}
