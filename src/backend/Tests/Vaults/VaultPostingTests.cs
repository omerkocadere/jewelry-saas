using KuyumSmart.Application.Sales.CancelSale;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.Vaults.GetVaultTransactions;
using KuyumSmart.Application.VaultTransfers.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// The drawer's single writer, against a real server: the transaction a source's lines go into, two
/// lines on one valuable in one save, and a cancelled fiş putting the drawer back where it was.
/// </summary>
/// <remarks>
/// <para><b>Against a real server</b>, because every rule here is about rows: the second line of a
/// source must find the transaction the first one opened in the same unit of work, the second line of a
/// valuable the balance row — a fresh lookup would insert a duplicate against a unique index — and a
/// cancellation must move the stored balances back by exactly what the fiş moved them, inside the
/// fiş's own transaction.</para>
///
/// <para>The fiş: the tenant buys two lots of 22-ayar hurda, 2,60 g for ₺10.000 and 1,30 g for ₺5.000,
/// and pays ₺15.000 out of Kasa, which opened the day with ₺20.000.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class VaultPostingTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    private static readonly ValuableRef Scrap22 = ValuableRef.Gold(Karat.Karat22);
    private static readonly ValuableRef Lira = ValuableRef.Cash(SettlementUnit.TRY);

    private static readonly DateTimeOffset Morning = new(2026, 9, 17, 9, 0, 0, TimeSpan.Zero);

    private sealed record Fis(int VaultId, int DepoId, int DocumentId, int OpeningTransactionId);

    /// <summary>
    /// Seeds Kasa with its opening lira and a second drawer, Depo, completes the fiş, and posts it
    /// through the writer.
    /// </summary>
    private async Task<Fis> SeedAndPostAsync()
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
        var depo = Vault.OpenDrawer("Depo", store.Id);
        depo.TenantId = Tenant;
        db.Vaults.AddRange(vault, depo);
        await db.SaveChangesAsync();

        var yesterday = Morning.AddDays(-1);
        var openingDay = VaultTransaction.Open(vault.Id, VaultSourceKind.Manual, sourceId: null, yesterday);
        openingDay.TenantId = Tenant;

        var opening = VaultMovement.Create(
            openingDay,
            Lira,
            20_000m,
            VaultMovementType.OpeningBalance,
            new VaultMovementContext(yesterday, null, "Ayşe")
        );
        var till = VaultBalance.Open(vault.Id, Lira);
        Assert.True(till.TryApply(opening));
        db.VaultMovements.Add(opening);
        db.VaultBalances.Add(till);

        SaleDocumentItem[] items = [FisLines.Given(15_000m)];
        SaleDocumentTender[] tenders = [FisLines.Taken(10_000m, 2.60m), FisLines.Taken(5_000m, 1.30m)];

        var document = SaleDocument.Complete(
            "2026-00001",
            store.Id,
            vault.Id,
            counterpartyId: null,
            DisplayCurrency.TRY,
            SaleKind.Gold,
            items,
            tenders,
            LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
            new SaleSeal(7_000m, PureGoldRateSource.Feed, null, 0m),
            new SaleDocumentContext(Morning, null, "Ayşe"),
            IdentificationStamps.Small
        );
        db.SaleDocuments.Add(document);
        await db.SaveChangesAsync();

        // What CompleteSaleDocumentCommand writes after the document: every line through the writer,
        // into the fiş's transaction on the drawer, asked for once per line, then one save.
        var posting = new VaultPosting(db);
        var context = new VaultMovementContext(Morning, null, "Ayşe");

        async Task<VaultTransaction> FisOnKasa() =>
            await posting.EnsureTransactionAsync(
                vault.Id,
                VaultSourceKind.SaleDocument,
                document.Id,
                Morning,
                CancellationToken.None
            );

        foreach (var item in items)
        {
            var line = VaultMovement.Create(
                await FisOnKasa(),
                item.Asset!,
                item.Quantity,
                VaultMovementType.SaleItemOut,
                context
            );
            Assert.True((await posting.ApplyAsync(line, CancellationToken.None)).IsSuccess);
        }

        foreach (var tender in tenders)
        {
            var line = VaultMovement.Create(
                await FisOnKasa(),
                tender.Asset,
                tender.SettledQuantity,
                VaultMovementType.SaleTender,
                context
            );
            Assert.True((await posting.ApplyAsync(line, CancellationToken.None)).IsSuccess);
        }

        await db.SaveChangesAsync();

        return new Fis(vault.Id, depo.Id, document.Id, openingDay.Id);
    }

    /// <summary>Clears what this class seeds that its neighbours do not clear themselves.</summary>
    /// <remarks>After the test as well as before it: a drawer with history cannot be deleted.</remarks>
    private static async Task ClearAsync(DbContext db)
    {
        await db.Set<VaultMovement>().ExecuteDeleteAsync();
        await db.Set<VaultTransaction>().ExecuteDeleteAsync();
        await db.Set<VaultTransfer>().ExecuteDeleteAsync();
    }

    private async Task WithFisAsync(Func<Fis, Task> test)
    {
        var fis = await SeedAndPostAsync();

        try
        {
            await test(fis);
        }
        finally
        {
            await using var db = fixture.CreateContext();
            await ClearAsync(db);
        }
    }

    private async Task<Dictionary<ValuableRef, decimal>> BalancesAsync(int vaultId)
    {
        await using var db = fixture.CreateContext();

        var rows = await VaultBalanceRows.RowsAsync(
            db.VaultBalances.Where(b => b.VaultId == vaultId),
            CancellationToken.None
        );

        // One row per valuable — ToDictionary throws on the duplicate a second lookup would insert.
        return rows.ToDictionary(r => r.Asset, r => r.Quantity);
    }

    /// <summary>A source's transactions, each with its lines, as the database holds them.</summary>
    private async Task<List<VaultTransaction>> TransactionsOfAsync(VaultSourceKind kind, int sourceId)
    {
        await using var db = fixture.CreateContext();

        return await db
            .VaultTransactions.AsNoTracking()
            .Include(t => t.Movements)
            .Where(t => t.SourceKind == kind && t.SourceId == sourceId)
            .OrderBy(t => t.VaultId)
            .ToListAsync();
    }

    private async Task CancelAsync(int documentId, DateTimeOffset at)
    {
        var user = new FakeCurrentUser();

        await using var context = fixture.CreateContext(user);

        var handler = new CancelSaleDocumentCommandHandler(
            context,
            user,
            new VaultPosting(context),
            new FixedTimeProvider(at)
        );

        var result = await handler.Handle(new CancelSaleDocumentCommand(documentId, "İade"), CancellationToken.None);

        Assert.True(result.IsSuccess);
    }

    [RequiresDockerFact]
    public Task TwoLinesOfOneValuable_InOneSave_ShareOneBalanceRow() =>
        WithFisAsync(async fis =>
        {
            var balances = await BalancesAsync(fis.VaultId);

            // The hurda row did not exist before the fiş: the first lot opened it, the second found it.
            Assert.Equal(3.90m, balances[Scrap22]);
            Assert.Equal(5_000m, balances[Lira]);
            Assert.Equal(2, balances.Count);
        });

    [RequiresDockerFact]
    public Task ThreeLinesOfOneSource_InOneSave_ShareOneTransaction() =>
        WithFisAsync(async fis =>
        {
            // Asked for three times before anything was saved: the first call opened it, the other
            // two found it among the tracked rows.
            var transaction = Assert.Single(await TransactionsOfAsync(VaultSourceKind.SaleDocument, fis.DocumentId));

            Assert.Equal(fis.VaultId, transaction.VaultId);
            Assert.Equal(Morning, transaction.OccurredAt);
            Assert.Equal(3, transaction.Movements.Count);
            Assert.All(transaction.Movements, m => Assert.Equal(fis.VaultId, m.VaultId));
        });

    [RequiresDockerFact]
    public Task CancellingTheFis_PutsTheDrawerBack_InsideTheFisOwnTransaction() =>
        WithFisAsync(async fis =>
        {
            await CancelAsync(fis.DocumentId, Morning.AddDays(2));

            var balances = await BalancesAsync(fis.VaultId);

            // Back to the morning: the hurda row stays, at nothing, and the till holds its opening lira.
            Assert.Equal(0m, balances[Scrap22]);
            Assert.Equal(20_000m, balances[Lira]);

            // Still one transaction, still at the time the fiş was rung up; the undo is three more
            // lines of it, each the opposite of an original.
            var transaction = Assert.Single(await TransactionsOfAsync(VaultSourceKind.SaleDocument, fis.DocumentId));
            Assert.Equal(Morning, transaction.OccurredAt);

            var reversals = transaction.Movements.Where(m => m.MovementType == VaultMovementType.Reversal).ToList();
            Assert.Equal([-2.60m, -1.30m, 15_000m], reversals.Select(m => m.Quantity).Order());
            Assert.All(reversals, m => Assert.Equal(Morning.AddDays(2), m.OccurredAt));

            await using var db = fixture.CreateContext();
            Assert.Equal(
                SaleDocumentStatus.Cancelled,
                (await db.SaleDocuments.SingleAsync(d => d.Id == fis.DocumentId)).Status
            );
        });

    /// <summary>What the drawer's history says it held right after the fiş, by valuable.</summary>
    private async Task<Dictionary<string, decimal>> HeldAfterTheFisAsync(Fis fis, int pageSize)
    {
        var user = new FakeCurrentUser();

        await using var context = fixture.CreateContext(user);

        var page = await new GetVaultTransactionsQueryHandler(context, user).Handle(
            new GetVaultTransactionsQuery { VaultId = fis.VaultId, PageSize = pageSize },
            CancellationToken.None
        );

        Assert.True(page.IsSuccess);

        // Newest first, so the fiş leads its page whatever the page's size: the opening is a day older.
        var block = Assert.Single(page.Value.Items, t => t.SourceKind == VaultSourceKind.SaleDocument);

        return block.BalancesAfter.ToDictionary(b => b.Asset.AssetKey, b => b.Quantity);
    }

    [RequiresDockerFact]
    public Task TheHistory_SaysWhatTheDrawerHeldRightAfterTheFis_AndStillDoesOnceItIsCancelled() =>
        WithFisAsync(async fis =>
        {
            // ₺20.000 less the ₺15.000 paid out, and the two lots of hurda the fiş brought in.
            var held = new Dictionary<string, decimal>
            {
                [ValuableRefDto.From(Lira).AssetKey] = 5_000m,
                [ValuableRefDto.From(Scrap22).AssetKey] = 3.90m,
            };

            Assert.Equal(held, await HeldAfterTheFisAsync(fis, pageSize: 50));

            // Cancelled two days on: the undo is three later lines of the same block. A fiş has no leg
            // of its own to carry a balance, so the figure comes from its drawer lines — read once for
            // the page, with every other block's — and it is the one right after the sale, before the
            // undoing, counted back from a drawer that now holds its opening ₺20.000 and no hurda.
            await CancelAsync(fis.DocumentId, Morning.AddDays(2));

            Assert.Equal(held, await HeldAfterTheFisAsync(fis, pageSize: 50));

            // And on a page it has to itself, where the opening before it is not there to count from.
            Assert.Equal(held, await HeldAfterTheFisAsync(fis, pageSize: 1));
        });

    [RequiresDockerFact]
    public Task CancellingAFisThatMovedOneValuableBothWays_IsJudgedOnItsNet() =>
        WithFisAsync(async fis =>
        {
            // On Depo the fiş took ₺10.000 in and then paid ₺8.000 out, leaving ₺2.000. Undone in the
            // order it was written, the ₺10.000 would leave first — from ₺2.000 — and the cancel would be
            // refused over money the ₺8.000 coming back covers. Arrivals first, it nets to nought.
            async Task PostOnDepoAsync(decimal quantity, VaultMovementType type)
            {
                await using var db = fixture.CreateContext();
                await PostUnsavedAsync(
                    db,
                    fis.DepoId,
                    VaultSourceKind.SaleDocument,
                    fis.DocumentId,
                    Lira,
                    quantity,
                    type,
                    Morning
                );
                await db.SaveChangesAsync();
            }

            // Saved one at a time, so the ₺10.000 is the earlier line — the order an undo would follow.
            await PostOnDepoAsync(10_000m, VaultMovementType.SaleTender);
            await PostOnDepoAsync(8_000m, VaultMovementType.SaleItemOut);

            await CancelAsync(fis.DocumentId, Morning.AddDays(1));

            Assert.Equal(0m, (await BalancesAsync(fis.DepoId))[Lira]);
        });

    [RequiresDockerFact]
    public Task EachHandTypedMovement_IsATransactionOfItsOwn() =>
        WithFisAsync(async fis =>
        {
            await using (var context = fixture.CreateContext())
            {
                // Two in one unit of work, on the same drawer at the same second.
                var posting = new VaultPosting(context);
                var at = Morning.AddHours(3);

                foreach (var amount in new[] { 100m, 200m })
                {
                    var transaction = await posting.EnsureTransactionAsync(
                        fis.VaultId,
                        VaultSourceKind.Manual,
                        sourceId: null,
                        at,
                        CancellationToken.None
                    );

                    var deposit = VaultMovement.Create(
                        transaction,
                        Lira,
                        amount,
                        VaultMovementType.Deposit,
                        new VaultMovementContext(at, null, "Ayşe")
                    );
                    Assert.True((await posting.ApplyAsync(deposit, CancellationToken.None)).IsSuccess);
                }

                await context.SaveChangesAsync();
            }

            await using var db = fixture.CreateContext();

            var handTyped = await db
                .VaultTransactions.AsNoTracking()
                .Include(t => t.Movements)
                .Where(t => t.VaultId == fis.VaultId && t.SourceKind == VaultSourceKind.Manual)
                .ToListAsync();

            // The opening balance and the two deposits: three transactions, one line each.
            Assert.Equal(3, handTyped.Count);
            Assert.All(handTyped, t => Assert.Null(t.SourceId));
            Assert.All(handTyped, t => Assert.Single(t.Movements));
            Assert.Contains(handTyped, t => t.Id == fis.OpeningTransactionId);
        });

    /// <summary>Opens a transaction on a drawer through the writer and posts one movement into it, unsaved.</summary>
    private static async Task PostUnsavedAsync(
        ApplicationDbContext db,
        int vaultId,
        VaultSourceKind kind,
        int? sourceId,
        ValuableRef asset,
        decimal quantity,
        VaultMovementType type,
        DateTimeOffset at
    )
    {
        var posting = new VaultPosting(db);

        var transaction = await posting.EnsureTransactionAsync(vaultId, kind, sourceId, at, CancellationToken.None);
        var movement = VaultMovement.Create(
            transaction,
            asset,
            quantity,
            type,
            new VaultMovementContext(at, null, "Ayşe")
        );

        Assert.True((await posting.ApplyAsync(movement, CancellationToken.None)).IsSuccess);
    }

    [RequiresDockerFact]
    public Task TwoWritersOpeningOneTransaction_TheSecondGetsTheConcurrencyConflict() =>
        WithFisAsync(async fis =>
        {
            var at = Morning.AddHours(5);

            await using var first = fixture.CreateContext();
            await using var second = fixture.CreateContext();

            // Both look before either saves, so both open transfer 9's transaction on Kasa. Lira on one
            // and hurda on the other: different balance rows, so the header is the only thing to collide.
            await PostUnsavedAsync(
                first,
                fis.VaultId,
                VaultSourceKind.VaultTransfer,
                9,
                Lira,
                100m,
                VaultMovementType.TransferIn,
                at
            );
            await PostUnsavedAsync(
                second,
                fis.VaultId,
                VaultSourceKind.VaultTransfer,
                9,
                Scrap22,
                1m,
                VaultMovementType.TransferIn,
                at
            );

            await first.SaveChangesAsync();

            // The exception every handler already answers with a retryable conflict — not a raw failure.
            var conflict = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
            var cause = Assert.IsType<DbUpdateException>(conflict.InnerException);
            Assert.Contains("'IX_VaultTransactions_VaultId_SourceKind_SourceId'", cause.InnerException!.Message);

            // One transaction, holding only the first writer's line.
            var transaction = Assert.Single(await TransactionsOfAsync(VaultSourceKind.VaultTransfer, 9));
            var line = Assert.Single(transaction.Movements);
            Assert.Equal(Lira, line.Asset);
        });

    [RequiresDockerFact]
    public Task TheRaceIsRecognised_WhateverLanguageTheLoginReadsErrorsIn() =>
        WithFisAsync(async fis =>
        {
            var at = Morning.AddHours(5).AddMinutes(30);

            await using var first = fixture.CreateContext();
            await using var second = fixture.CreateContext();

            await PostUnsavedAsync(
                first,
                fis.VaultId,
                VaultSourceKind.VaultTransfer,
                10,
                Lira,
                100m,
                VaultMovementType.TransferIn,
                at
            );
            await PostUnsavedAsync(
                second,
                fis.VaultId,
                VaultSourceKind.VaultTransfer,
                10,
                Scrap22,
                1m,
                VaultMovementType.TransferIn,
                at
            );

            // The German message does not quote the index name ("…eindeutigen IX_…-Index"). The connection
            // is opened here so EF keeps it — and the session's language — through the save.
            await second.Database.OpenConnectionAsync();
            await second.Database.ExecuteSqlRawAsync("SET LANGUAGE Deutsch");

            await first.SaveChangesAsync();

            var conflict = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
            var cause = Assert.IsType<DbUpdateException>(conflict.InnerException);
            Assert.DoesNotContain("'IX_VaultTransactions_VaultId_SourceKind_SourceId'", cause.InnerException!.Message);
            Assert.Contains("IX_VaultTransactions_VaultId_SourceKind_SourceId", cause.InnerException.Message);
        });

    [RequiresDockerFact]
    public Task AnyOtherUniqueViolation_StaysWhatItWas() =>
        WithFisAsync(async fis =>
        {
            var at = Morning.AddHours(6);
            var dollar = ValuableRef.Cash(SettlementUnit.USD);

            await using var first = fixture.CreateContext();
            await using var second = fixture.CreateContext();

            // Two hand-typed deposits — two transactions, nothing shared — each opening Kasa's first dollar
            // row. The balance index refuses the second, and that is not the transaction race.
            await PostUnsavedAsync(
                first,
                fis.VaultId,
                VaultSourceKind.Manual,
                null,
                dollar,
                10m,
                VaultMovementType.Deposit,
                at
            );
            await PostUnsavedAsync(
                second,
                fis.VaultId,
                VaultSourceKind.Manual,
                null,
                dollar,
                20m,
                VaultMovementType.Deposit,
                at
            );

            await first.SaveChangesAsync();

            // Exactly DbUpdateException: ThrowsAsync refuses a derived type, so a concurrency conflict fails here.
            var failure = await Assert.ThrowsAsync<DbUpdateException>(() => second.SaveChangesAsync());
            Assert.Contains(
                "IX_VaultBalances_VaultId_Kind_Currency_Purity_GoldCoinId",
                failure.InnerException!.Message
            );
        });

    [RequiresDockerFact]
    public Task ATransfer_HasATransactionAtEachEnd_AndItsReturnJoinsTheOneItLeftFrom() =>
        WithFisAsync(async fis =>
        {
            var sentAt = Morning.AddHours(4);
            var actor = new FakeCurrentUser();
            int transferId;

            // Kasa sends ₺1.000 to Depo, Depo takes it — then, as its own step, the same transfer is
            // sent back to Kasa, the leg a refusal or a cancellation writes.
            await using (var context = fixture.CreateContext())
            {
                var transfer = VaultTransfer.Start(
                    fis.VaultId,
                    fis.DepoId,
                    sentAt,
                    "Depoya",
                    [VaultTransferItem.Create(Lira, 1_000m)]
                );
                context.VaultTransfers.Add(transfer);
                await context.SaveChangesAsync();
                transferId = transfer.Id;

                var posting = new VaultPosting(context);

                foreach (var leg in new[] { VaultTransferPosting.Leg.OutOfSource, VaultTransferPosting.Leg.IntoTarget })
                {
                    var posted = await VaultTransferPosting.PostAsync(
                        context,
                        posting,
                        transfer,
                        actor,
                        leg,
                        sentAt,
                        CancellationToken.None
                    );
                    Assert.True(posted.IsSuccess);
                }

                await context.SaveChangesAsync();
            }

            await using (var context = fixture.CreateContext())
            {
                var transfer = await context.VaultTransfers.Include(t => t.Items).SingleAsync(t => t.Id == transferId);

                var posted = await VaultTransferPosting.PostAsync(
                    context,
                    new VaultPosting(context),
                    transfer,
                    actor,
                    VaultTransferPosting.Leg.BackToSource,
                    sentAt.AddHours(1),
                    CancellationToken.None
                );
                Assert.True(posted.IsSuccess);

                await context.SaveChangesAsync();
            }

            var transactions = await TransactionsOfAsync(VaultSourceKind.VaultTransfer, transferId);

            Assert.Equal([fis.VaultId, fis.DepoId], transactions.Select(t => t.VaultId).Order());
            Assert.All(transactions, t => Assert.Equal(sentAt, t.OccurredAt));

            var kasa = transactions.Single(t => t.VaultId == fis.VaultId);
            Assert.Equal(
                [VaultMovementType.TransferOut, VaultMovementType.Reversal],
                kasa.Movements.OrderBy(m => m.Id).Select(m => m.MovementType)
            );

            var depo = transactions.Single(t => t.VaultId == fis.DepoId);
            Assert.Equal(VaultMovementType.TransferIn, Assert.Single(depo.Movements).MovementType);
        });
}
