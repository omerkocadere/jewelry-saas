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
/// at 5.000; the dollars are not counted at all. A second drawer in the same shop holds ₺5.000 and is
/// not being counted.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class VaultCountCloseTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    private static readonly ValuableRef Scrap22 = ValuableRef.ScrapGold(Karat.Karat22);
    private static readonly ValuableRef Lira = ValuableRef.Cash(SettlementUnit.TRY);
    private static readonly ValuableRef Dollar = ValuableRef.Cash(SettlementUnit.USD);

    private static readonly DateTimeOffset Morning = new(2026, 9, 17, 9, 0, 0, TimeSpan.Zero);

    private sealed record Sheet(int VaultId, int OtherVaultId, int CountId);

    /// <summary>Seeds the drawer, its opening balances and an open sheet.</summary>
    private async Task<Sheet> SeedAsync()
    {
        await using var db = fixture.CreateContext();

        await ClearAsync(db);
        await db.VaultBalances.ExecuteDeleteAsync();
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

        var vault = Vault.OpenDrawer("Kasa", store.Id);
        vault.TenantId = Tenant;
        db.Vaults.Add(vault);
        await db.SaveChangesAsync();

        // Opened second, so its rows sit right after the counted drawer's in the valuable index — the
        // neighbour a range lock would reach first.
        var other = Vault.OpenDrawer("Vitrin", store.Id);
        other.TenantId = Tenant;
        db.Vaults.Add(other);
        await db.SaveChangesAsync();

        (int VaultId, ValuableRef Asset, decimal Quantity)[] openings =
        [
            (vault.Id, Scrap22, 30m),
            (vault.Id, Lira, 5_000m),
            (vault.Id, Dollar, 200m),
            (other.Id, Lira, 5_000m),
        ];

        foreach (var (vaultId, asset, quantity) in openings)
        {
            var opening = VaultMovement.Create(
                VaultTransaction.Open(vaultId, VaultSourceKind.Manual, sourceId: null, Morning.AddDays(-1)),
                asset,
                quantity,
                VaultMovementType.OpeningBalance,
                new VaultMovementContext(Morning.AddDays(-1), null, "Ayşe")
            );

            var balance = VaultBalance.Open(vaultId, asset);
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

        return new Sheet(vault.Id, other.Id, sheet.Id);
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
        await db.Set<VaultTransaction>().ExecuteDeleteAsync();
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
            Assert.Equal(3, await db.VaultMovements.CountAsync(m => m.VaultId == sheet.VaultId));

            var balances = await db.VaultBalances.Where(b => b.VaultId == sheet.VaultId).ToListAsync();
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
    /// A payout rung up at the counted drawer while its sheet is closing waits for it; a payout at the
    /// next drawer does not.
    /// </summary>
    /// <remarks>
    /// <para>The clock is the seam: the close reads it once, straight after it has read the balances, so
    /// both payouts are started from inside that read — the exact gap a busy counter could land in.</para>
    ///
    /// <para><b>The other drawer goes first, and must finish.</b> The table here holds a handful of rows,
    /// which is when the optimizer would rather scan it — and a scan under the close's range lock holds
    /// every drawer in every shop. The neighbour completing while the close is still open is what says
    /// the lock is the counted drawer's alone.</para>
    ///
    /// <para><b>The counted drawer's payout must not finish</b> in three quarters of a second; without the
    /// lock it commits in a few milliseconds and the sheet goes on to save differences against a balance
    /// that has already changed. Once the sheet is saved it goes through, against the balance the close
    /// never touched: nobody is refused, and the lira line still reads even, because at the close it
    /// was.</para>
    /// </remarks>
    [RequiresDockerFact]
    public async Task APayoutDuringTheClose_WaitsForTheSheet_AndTheNextDrawerDoesNot()
    {
        var sheet = await SeedAsync();

        try
        {
            Task? payout = null;

            var clock = new ClockThatLetsASellerIn(
                Morning.AddHours(1),
                () =>
                {
                    var elsewhere = Task.Run(() => PayOutAsync(sheet.OtherVaultId, 2_000m));

                    Assert.True(
                        elsewhere.Wait(TimeSpan.FromSeconds(10)),
                        "A payout at another drawer waited for this close: the lock reached beyond the counted drawer."
                    );

                    payout = Task.Run(() => PayOutAsync(sheet.VaultId, 1_000m));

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

            var tills = await db
                .VaultBalances.Where(b => b.Currency == SettlementUnit.TRY)
                .ToDictionaryAsync(b => b.VaultId, b => b.Quantity);

            Assert.Equal(4_000m, tills[sheet.VaultId]);
            Assert.Equal(3_000m, tills[sheet.OtherVaultId]);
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

        var posting = new VaultPosting(context);

        var withdrawal = VaultMovement.Create(
            await posting.EnsureTransactionAsync(
                vaultId,
                VaultSourceKind.Manual,
                sourceId: null,
                Morning.AddHours(1),
                CancellationToken.None
            ),
            Lira,
            amount,
            VaultMovementType.Withdrawal,
            new VaultMovementContext(Morning.AddHours(1), null, "Mehmet")
        );

        var posted = await posting.ApplyAsync(withdrawal, CancellationToken.None);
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
