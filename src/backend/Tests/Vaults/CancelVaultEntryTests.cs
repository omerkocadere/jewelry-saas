using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Vaults.CancelEntry;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.Vaults.GetVaultTransactions;
using KuyumSmart.Application.Vaults.RecordMovement;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using static KuyumSmart.Tests.TestSupport.EmptyDrawer;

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
    /// <summary>When the entry was typed — the day before it is noticed.</summary>
    private static readonly DateTimeOffset Yesterday = new(2026, 9, 25, 16, 0, 0, TimeSpan.Zero);

    /// <summary>When the mistake is noticed and taken back.</summary>
    private static readonly DateTimeOffset Today = new(2026, 9, 26, 10, 0, 0, TimeSpan.Zero);

    [RequiresDockerFact]
    public async Task Cancelling_ReversesEveryLine_AndTheHistoryShowsItCancelled()
    {
        var vaultId = await SeedAsync(fixture);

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
            Assert.Contains(
                row.Legs,
                leg => leg.MovementType == VaultMovementType.Reversal && leg.Description == "Yanlış kasa"
            );
        }
        finally
        {
            await ClearAsync(fixture);
        }
    }

    [RequiresDockerFact]
    public async Task TheUndo_IsDatedAtTheEntry_NotAtTheDayItWasNoticed()
    {
        // ₺5.000 typed yesterday that was never there. Dated today, the undo would leave yesterday's
        // drawer holding it and hand ₺5.000 back to today — the tenant's ruling was that the mistake reads
        // as never having happened.
        var vaultId = await SeedAsync(fixture);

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
            await ClearAsync(fixture);
        }
    }

    [RequiresDockerFact]
    public async Task AnEntryAlreadyTakenBack_IsNotTakenBackTwice()
    {
        var vaultId = await SeedAsync(fixture);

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
            await ClearAsync(fixture);
        }
    }

    [RequiresDockerFact]
    public async Task ADepositTheDrawerHasSinceSpent_CannotBeTakenBack()
    {
        // ₺1.000 in, ₺800 out since. Taking the ₺1.000 back would leave the drawer at −₺800 — money that
        // is not there. Refused, and nothing written.
        var vaultId = await SeedAsync(fixture);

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
            await RecordAsync(
                user,
                vaultId,
                VaultMovementType.Withdrawal,
                replaces: null,
                Cash(SettlementUnit.TRY, 800m)
            );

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
            await ClearAsync(fixture);
        }
    }

    [RequiresDockerFact]
    public async Task OnlyAHandTypedEntry_IsTakenBackHere()
    {
        // A transfer's movements undone alone would leave the transfer itself delivered; it is cancelled
        // on its own screen, which undoes both.
        var vaultId = await SeedAsync(fixture);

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
            await ClearAsync(fixture);
        }
    }

    [RequiresDockerFact]
    public async Task ACorrection_ReplacesTheWrongEntryInOneSave_JudgedOnItsNet()
    {
        // ₺4.600 opened; ₺500 withdrawn where ₺4.600 was meant. The correction takes the ₺500 back and
        // withdraws ₺4.600: ₺4.100 + ₺500 − ₺4.600 = 0. Withdrawing first would have been refused at
        // −₺500 on the way — arrivals go first, so only a correction the drawer truly cannot cover is.
        var vaultId = await SeedAsync(fixture);

        try
        {
            var user = new FakeCurrentUser();
            await RecordAsync(
                user,
                vaultId,
                VaultMovementType.OpeningBalance,
                replaces: null,
                Cash(SettlementUnit.TRY, 4_600m)
            );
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
            await ClearAsync(fixture);
        }
    }

    [RequiresDockerFact]
    public async Task ACorrectionOfAnEntryThatCannotBeTakenBack_WritesNothing()
    {
        var vaultId = await SeedAsync(fixture);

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
            await ClearAsync(fixture);
        }
    }

    [RequiresDockerFact]
    public async Task AnEntryACountHasSinceClosedOver_IsTakenBackAtTheUndo()
    {
        // Typed yesterday at 16:00, counted at 19:00: the count measured the drawer against a book with
        // the typo in it, and the difference it recorded is that typo. Dated back at 16:00 the undo would
        // rewrite the book under the count — and a correction booked from the count would land twice.
        // Dated at the undo it lands after the count, the way a cancelled fiş does.
        var vaultId = await SeedAsync(fixture);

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
            await CloseCountAsync(vaultId, closedAt: Yesterday.AddHours(3));

            Assert.True((await CancelAsync(user, vaultId, entry, reason: null)).IsSuccess);

            Assert.Equal(Today, await UndoDateAsync(user, entry));
        }
        finally
        {
            await ClearAsync(fixture);
        }
    }

    [RequiresDockerFact]
    public async Task ACountClosedBeforeTheEntry_LeavesTheUndoAtTheEntry()
    {
        // The morning count closed before the typo was typed, so it never saw it: the entry's period is
        // still open, and the undo keeps the entry's date.
        var vaultId = await SeedAsync(fixture);

        try
        {
            var user = new FakeCurrentUser();
            await CloseCountAsync(vaultId, closedAt: Yesterday.AddHours(-7));
            var entry = await RecordAsync(
                user,
                vaultId,
                VaultMovementType.Deposit,
                replaces: null,
                Cash(SettlementUnit.TRY, 5_000m)
            );

            Assert.True((await CancelAsync(user, vaultId, entry, reason: null)).IsSuccess);

            Assert.Equal(Yesterday, await UndoDateAsync(user, entry));
        }
        finally
        {
            await ClearAsync(fixture);
        }
    }

    [RequiresDockerFact]
    public async Task ACountClosedAtTheEntrysVeryMoment_IsTakenBackAtTheUndo()
    {
        // A count closed at the entry's own instant may or may not have seen it — nothing records which
        // came first. Dated at the undo the reversal is right either way; dated back at the entry it
        // rewrites the book under the count whenever the count did see it. So the tie is a closed period.
        var vaultId = await SeedAsync(fixture);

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
            await CloseCountAsync(vaultId, closedAt: Yesterday);

            Assert.True((await CancelAsync(user, vaultId, entry, reason: null)).IsSuccess);

            Assert.Equal(Today, await UndoDateAsync(user, entry));
        }
        finally
        {
            await ClearAsync(fixture);
        }
    }

    [RequiresDockerFact]
    public async Task TwoCorrectionsOfOneEntry_Racing_TakeItBackOnce()
    {
        // ₺500 typed with the wrong date, and "Düzelt" pressed on two phones at once. Each takes the ₺500
        // back and puts ₺500 in: nought on the lira row. Were that row left unwritten, no row version
        // would tell the two apart and both would commit — the entry taken back twice, beside two
        // replacements. VaultPosting writes every row it touches, so the second save is the conflict
        // every handler answers.
        var vaultId = await SeedAsync(fixture);

        try
        {
            var user = new FakeCurrentUser();
            var entry = await RecordAsync(
                user,
                vaultId,
                VaultMovementType.Deposit,
                replaces: null,
                Cash(SettlementUnit.TRY, 500m)
            );

            await using var first = fixture.CreateContext(user);
            await using var second = fixture.CreateContext(user);
            await StageCorrectionAsync(first, user, vaultId, entry);
            await StageCorrectionAsync(second, user, vaultId, entry);

            await first.SaveChangesAsync();
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());

            await using var db = fixture.CreateContext(user);
            Assert.Equal(
                1,
                await db.VaultMovements.CountAsync(m =>
                    m.VaultTransactionId == entry && m.MovementType == VaultMovementType.Reversal
                )
            );
            Assert.Equal(500m, await db.VaultBalances.Where(b => b.VaultId == vaultId).SumAsync(b => b.Quantity));
        }
        finally
        {
            await ClearAsync(fixture);
        }
    }

    [RequiresDockerFact]
    public async Task AnEntryOnAnotherDrawer_IsNotReachedThroughThisOne()
    {
        // The drawer in the route is the one VaultAccess checked. An id from another drawer reads as not
        // found there — for a cancel and for a correction alike — rather than being reversed on a drawer
        // nobody asked about.
        var vaultId = await SeedAsync(fixture);

        try
        {
            var user = new FakeCurrentUser();
            var other = await OpenSecondDrawerAsync();
            var entry = await RecordAsync(
                user,
                vaultId,
                VaultMovementType.Deposit,
                replaces: null,
                Cash(SettlementUnit.TRY, 1_000m)
            );

            var cancelled = await CancelAsync(user, other, entry, reason: null);
            Assert.Equal(VaultErrors.TransactionNotFound(entry).Code, cancelled.Error.Code);

            var corrected = await RecordResultAsync(
                user,
                other,
                VaultMovementType.Deposit,
                replaces: entry,
                Cash(SettlementUnit.TRY, 100m)
            );
            Assert.Equal(VaultErrors.TransactionNotFound(entry).Code, corrected.Error.Code);

            await AssertNothingTakenBackAsync(vaultId, other);
        }
        finally
        {
            await ClearAsync(fixture);
        }
    }

    [RequiresDockerFact]
    public async Task ASellerNotOnTheDrawer_CannotTakeItsEntriesBack()
    {
        // Taking back is recording, and recording is for whoever works the drawer. A seller with no
        // assignment to it — and no store whose kasa it is — is refused before the entry is looked up.
        var vaultId = await SeedAsync(fixture);

        try
        {
            var entry = await RecordAsync(
                new FakeCurrentUser(),
                vaultId,
                VaultMovementType.Deposit,
                replaces: null,
                Cash(SettlementUnit.TRY, 1_000m)
            );

            FakeCurrentUser seller;
            await using (var db = fixture.CreateContext())
                seller = await CounterSeller.EnsureAsync(db);

            Assert.Equal(VaultErrors.NotAssigned, (await CancelAsync(seller, vaultId, entry, reason: null)).Error);

            var corrected = await RecordResultAsync(
                seller,
                vaultId,
                VaultMovementType.Deposit,
                replaces: entry,
                Cash(SettlementUnit.TRY, 100m)
            );
            Assert.Equal(VaultErrors.NotAssigned, corrected.Error);

            await AssertNothingTakenBackAsync(vaultId);
        }
        finally
        {
            await ClearAsync(fixture);
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    /// <summary>A count on the drawer, already closed at <paramref name="closedAt"/>.</summary>
    private async Task CloseCountAsync(int vaultId, DateTimeOffset closedAt)
    {
        await using var db = fixture.CreateContext();

        var count = VaultCount.Open(vaultId, closedAt.AddMinutes(-30), notes: null, lines: []);
        Assert.True(count.Close(userId: 1, closedAt));
        db.VaultCounts.Add(count);
        await db.SaveChangesAsync();
    }

    /// <summary>When the undo of <paramref name="entry"/> is dated.</summary>
    private async Task<DateTimeOffset> UndoDateAsync(ICurrentUser user, int entry)
    {
        await using var db = fixture.CreateContext(user);

        return await db
            .VaultMovements.Where(m => m.VaultTransactionId == entry && m.MovementType == VaultMovementType.Reversal)
            .Select(m => m.OccurredAt)
            .SingleAsync();
    }

    /// <summary>
    /// Everything "Düzelt" writes for a ₺500 entry re-typed as the same ₺500, on its own context and not
    /// yet saved — two of these are two phones.
    /// </summary>
    private static async Task StageCorrectionAsync(
        IApplicationDbContext db,
        ICurrentUser user,
        int vaultId,
        int entryId
    )
    {
        var wrong = await HandTypedEntries.FindCancellableAsync(db, vaultId, entryId, CancellationToken.None);
        Assert.True(wrong.IsSuccess);

        var posting = new VaultPosting(db);
        var movements = await HandTypedEntries.ReversalsAsync(
            db,
            wrong.Value,
            user,
            reason: null,
            Today,
            CancellationToken.None
        );

        var right = await posting.EnsureTransactionAsync(
            vaultId,
            VaultSourceKind.Manual,
            sourceId: null,
            Today,
            CancellationToken.None
        );
        movements.Add(
            VaultMovement.Create(
                right,
                ValuableRef.Cash(SettlementUnit.TRY),
                500m,
                VaultMovementType.Deposit,
                new VaultMovementContext(Today, user.UserId, user.FullName, Description: null)
            )
        );

        Assert.True((await posting.ApplyAllAsync(movements, CancellationToken.None)).IsSuccess);
    }

    /// <summary>A second drawer in the seeded store; its id.</summary>
    private async Task<int> OpenSecondDrawerAsync()
    {
        await using var db = fixture.CreateContext();

        var vitrin = Vault.OpenDrawer("Vitrin", await db.Stores.Select(s => s.Id).SingleAsync());
        vitrin.TenantId = Tenant;
        db.Vaults.Add(vitrin);
        await db.SaveChangesAsync();

        return vitrin.Id;
    }

    /// <summary>No undo anywhere, and no entry on <paramref name="vaultIds"/> but the one being refused.</summary>
    private async Task AssertNothingTakenBackAsync(params int[] vaultIds)
    {
        await using var db = fixture.CreateContext();

        Assert.False(await db.VaultMovements.AnyAsync(m => m.MovementType == VaultMovementType.Reversal));
        Assert.Equal(1, await db.VaultTransactions.CountAsync(t => vaultIds.Contains(t.VaultId)));
    }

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

        var handler = new CancelVaultEntryCommandHandler(db, user, new VaultPosting(db), new FixedTimeProvider(Today));

        return await handler.Handle(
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
}
