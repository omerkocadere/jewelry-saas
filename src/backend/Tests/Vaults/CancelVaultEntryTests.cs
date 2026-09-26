using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Vaults.CancelEntry;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.Vaults.GetVaultTransactions;
using KuyumSmart.Application.Vaults.RecordMovement;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// A hand-typed entry typed wrong can be taken back — "İptal et" — or replaced by the right one —
/// "Düzelt" — and neither deletes or edits a line.
/// </summary>
/// <remarks>
/// <para>Until these existed a wrong entry could only be offset by typing its opposite as a new entry,
/// which left the mistake in the history as though it had happened.</para>
///
/// <para>Against a real server, through the real handlers, and read back through the history's own
/// query: "cancelled" is only true if the screen the jeweler reads says so.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class CancelVaultEntryTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    /// <summary>When the entry was typed — the day before it is noticed.</summary>
    private static readonly DateTimeOffset Yesterday = new(2026, 9, 25, 16, 0, 0, TimeSpan.Zero);

    /// <summary>When the mistake is noticed and taken back.</summary>
    private static readonly DateTimeOffset Today = new(2026, 9, 26, 10, 0, 0, TimeSpan.Zero);

    [RequiresDockerFact]
    public async Task Cancelling_ReversesEveryLine_AndTheHistoryShowsItCancelled()
    {
        var vaultId = await SeedAsync();

        try
        {
            var user = new FakeCurrentUser();
            var entry = await RecordAsync(
                user,
                vaultId,
                VaultMovementType.OpeningBalance,
                replaces: null,
                Cash(SettlementUnit.TRY, 1_000m),
                Cash(SettlementUnit.USD, 100m)
            );

            var cancelled = await CancelAsync(user, vaultId, entry, "Yanlış kasa");
            Assert.True(cancelled.IsSuccess);

            await using var db = fixture.CreateContext(user);

            // Nothing deleted: the two lines and their two undos, and a drawer back where it was.
            Assert.Equal(4, await db.VaultMovements.CountAsync(m => m.VaultTransactionId == entry));
            Assert.Equal(0m, await db.VaultBalances.Where(b => b.VaultId == vaultId).SumAsync(b => b.Quantity));

            var row = Assert.Single((await HistoryAsync(db, user, vaultId)).Items);
            Assert.Equal(entry, row.Id);
            Assert.True(row.IsCancelled);
            Assert.Contains(row.Legs, leg => leg.MovementType == VaultMovementType.Reversal && leg.Description == "Yanlış kasa");
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task TheUndo_IsDatedAtTheEntry_NotAtTheDayItWasNoticed()
    {
        // ₺5.000 typed yesterday that was never there. Dated today, the undo would leave yesterday's
        // drawer holding it and hand ₺5.000 back to today — the shop's ruling was that the mistake reads
        // as never having happened.
        var vaultId = await SeedAsync();

        try
        {
            var user = new FakeCurrentUser();
            var entry = await RecordAsync(
                user,
                vaultId,
                VaultMovementType.Deposit,
                replaces: null,
                Cash(SettlementUnit.TRY, 5_000m)
            );

            Assert.True((await CancelAsync(user, vaultId, entry, reason: null)).IsSuccess);

            await using var db = fixture.CreateContext(user);

            var undo = await db.VaultMovements.SingleAsync(m =>
                m.VaultTransactionId == entry && m.MovementType == VaultMovementType.Reversal
            );
            Assert.Equal(Yesterday, undo.OccurredAt);
            Assert.Equal(-5_000m, undo.Quantity);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task AnEntryAlreadyTakenBack_IsNotTakenBackTwice()
    {
        var vaultId = await SeedAsync();

        try
        {
            var user = new FakeCurrentUser();
            var entry = await RecordAsync(
                user,
                vaultId,
                VaultMovementType.Deposit,
                replaces: null,
                Cash(SettlementUnit.TRY, 1_000m)
            );

            Assert.True((await CancelAsync(user, vaultId, entry, reason: null)).IsSuccess);

            var again = await CancelAsync(user, vaultId, entry, reason: null);
            Assert.Equal(VaultErrors.TransactionAlreadyCancelled, again.Error);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task ADepositTheDrawerHasSinceSpent_CannotBeTakenBack()
    {
        // ₺1.000 in, ₺800 out since. Taking the ₺1.000 back would leave the drawer at −₺800 — money that
        // is not there. Refused, and nothing written.
        var vaultId = await SeedAsync();

        try
        {
            var user = new FakeCurrentUser();
            var deposit = await RecordAsync(
                user,
                vaultId,
                VaultMovementType.Deposit,
                replaces: null,
                Cash(SettlementUnit.TRY, 1_000m)
            );
            await RecordAsync(user, vaultId, VaultMovementType.Withdrawal, replaces: null, Cash(SettlementUnit.TRY, 800m));

            var cancelled = await CancelAsync(user, vaultId, deposit, reason: null);
            Assert.Equal(VaultErrors.InsufficientQuantity, cancelled.Error);

            await using var db = fixture.CreateContext(user);
            Assert.Equal(200m, await db.VaultBalances.Where(b => b.VaultId == vaultId).SumAsync(b => b.Quantity));
            Assert.False(
                await db.VaultMovements.AnyAsync(m =>
                    m.VaultId == vaultId && m.MovementType == VaultMovementType.Reversal
                )
            );
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task OnlyAHandTypedEntry_IsTakenBackHere()
    {
        // A transfer's movements undone alone would leave the transfer itself delivered; it is cancelled
        // on its own screen, which undoes both.
        var vaultId = await SeedAsync();

        try
        {
            var user = new FakeCurrentUser();
            int transferHead;

            await using (var db = fixture.CreateContext(user))
            {
                var head = VaultTransaction.Open(vaultId, VaultSourceKind.VaultTransfer, sourceId: 999, Yesterday);
                db.VaultTransactions.Add(head);
                await db.SaveChangesAsync();
                transferHead = head.Id;
            }

            var cancelled = await CancelAsync(user, vaultId, transferHead, reason: null);
            Assert.Equal(VaultErrors.NotHandTyped, cancelled.Error);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task ACorrection_ReplacesTheWrongEntryInOneSave_JudgedOnItsNet()
    {
        // ₺4.600 opened; ₺500 withdrawn where ₺4.600 was meant. The correction takes the ₺500 back and
        // withdraws ₺4.600: ₺4.100 + ₺500 − ₺4.600 = 0. Withdrawing first would have been refused at
        // −₺500 on the way — arrivals go first, so only a correction the drawer truly cannot cover is.
        var vaultId = await SeedAsync();

        try
        {
            var user = new FakeCurrentUser();
            await RecordAsync(user, vaultId, VaultMovementType.OpeningBalance, replaces: null, Cash(SettlementUnit.TRY, 4_600m));
            var wrong = await RecordAsync(
                user,
                vaultId,
                VaultMovementType.Withdrawal,
                replaces: null,
                Cash(SettlementUnit.TRY, 500m)
            );

            var right = await RecordAsync(
                user,
                vaultId,
                VaultMovementType.Withdrawal,
                replaces: wrong,
                Cash(SettlementUnit.TRY, 4_600m)
            );

            await using var db = fixture.CreateContext(user);
            Assert.Equal(0m, await db.VaultBalances.Where(b => b.VaultId == vaultId).SumAsync(b => b.Quantity));

            var rows = (await HistoryAsync(db, user, vaultId)).Items.ToDictionary(r => r.Id);
            Assert.True(rows[wrong].IsCancelled);
            Assert.False(rows[right].IsCancelled);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task ACorrectionOfAnEntryThatCannotBeTakenBack_WritesNothing()
    {
        var vaultId = await SeedAsync();

        try
        {
            var user = new FakeCurrentUser();
            var entry = await RecordAsync(
                user,
                vaultId,
                VaultMovementType.Deposit,
                replaces: null,
                Cash(SettlementUnit.TRY, 1_000m)
            );
            Assert.True((await CancelAsync(user, vaultId, entry, reason: null)).IsSuccess);

            var result = await RecordResultAsync(
                user,
                vaultId,
                VaultMovementType.Deposit,
                replaces: entry,
                Cash(SettlementUnit.TRY, 100m)
            );
            Assert.Equal(VaultErrors.TransactionAlreadyCancelled, result.Error);

            await using var db = fixture.CreateContext(user);
            Assert.Equal(1, await db.VaultTransactions.CountAsync(t => t.VaultId == vaultId));
        }
        finally
        {
            await ClearAsync();
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static ValuableLineInput Cash(SettlementUnit currency, decimal quantity) =>
        new(ValuableKind.Cash, currency, Purity: null, GoldCoinId: null, quantity);

    private async Task<int> RecordAsync(
        ICurrentUser user,
        int vaultId,
        VaultMovementType type,
        int? replaces,
        params ValuableLineInput[] lines
    )
    {
        var result = await RecordResultAsync(user, vaultId, type, replaces, lines);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);

        return result.Value;
    }

    private async Task<Result<int>> RecordResultAsync(
        ICurrentUser user,
        int vaultId,
        VaultMovementType type,
        int? replaces,
        params ValuableLineInput[] lines
    )
    {
        await using var db = fixture.CreateContext(user);

        return await new RecordVaultMovementCommandHandler(
            db,
            user,
            StubGoldCoinCatalog.Empty,
            new VaultPosting(db),
            new FixedTimeProvider(Today)
        ).Handle(
            new RecordVaultMovementCommand(vaultId, type, lines, OccurredAt: Yesterday, Description: "Elle", replaces),
            CancellationToken.None
        );
    }

    private async Task<Result> CancelAsync(ICurrentUser user, int vaultId, int transactionId, string? reason)
    {
        await using var db = fixture.CreateContext(user);

        return await new CancelVaultEntryCommandHandler(db, user, new VaultPosting(db)).Handle(
            new CancelVaultEntryCommand(vaultId, transactionId, reason),
            CancellationToken.None
        );
    }

    private static async Task<PaginatedList<VaultTransactionDto>> HistoryAsync(
        IApplicationDbContext db,
        ICurrentUser user,
        int vaultId
    ) =>
        (
            await new GetVaultTransactionsQueryHandler(db, user).Handle(
                new GetVaultTransactionsQuery { VaultId = vaultId },
                CancellationToken.None
            )
        ).Value;

    private async Task<int> SeedAsync()
    {
        await ClearAsync();

        await using var db = fixture.CreateContext();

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

        var kasa = Vault.OpenDrawer("Kasa", store.Id);
        kasa.TenantId = Tenant;
        db.Vaults.Add(kasa);
        await db.SaveChangesAsync();

        return kasa.Id;
    }

    /// <summary>A drawer with history cannot be deleted — before the test and after it.</summary>
    private async Task ClearAsync()
    {
        await using var db = fixture.CreateContext();

        await db.VaultMovements.ExecuteDeleteAsync();
        await db.VaultTransactions.ExecuteDeleteAsync();
    }
}
