using System.Data.Common;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// What the database holds a drawer transaction to, past every factory.
/// </summary>
/// <remarks>
/// <para>A drawer's history is read by header: one per drawer and source, a hand-typed movement a header
/// of its own. A header that broke the pair — a source on a hand-typed one, none on a transfer — would
/// slip past the index that keeps a source to one header per drawer, and a second header for one fiş
/// would list the fiş twice. A movement under another drawer's header would move one drawer's balance
/// and show in another's history. <c>VaultTransaction.Open</c> and <c>VaultMovement.Create</c> refuse
/// all of it; these tests go around them, with plain SQL, to pin that the tables refuse it too.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class VaultTransactionConstraintTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    private const string SourceCheck = "CK_VaultTransactions_ManualHasNoSource";

    private sealed record Accounts(int First, int Second);

    private async Task<Accounts> SeedAccountsAsync()
    {
        await ClearAsync();

        await using var db = fixture.CreateContext();

        await db.VaultTransfers.ExecuteDeleteAsync();
        await db.SaleDocuments.ExecuteDeleteAsync();
        await db.VaultBalances.ExecuteDeleteAsync();
        await db.Vaults.ExecuteDeleteAsync();

        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        // Bank accounts need no store, and the rules are the same for every vault.
        var first = Vault.OpenBankAccount("Garanti POS", SettlementUnit.TRY);
        var second = Vault.OpenBankAccount("Akbank POS", SettlementUnit.TRY);
        first.TenantId = Tenant;
        second.TenantId = Tenant;
        db.Vaults.AddRange(first, second);
        await db.SaveChangesAsync();

        return new Accounts(first.Id, second.Id);
    }

    /// <summary>Writes one header straight into the table, past the factory, and returns its id.</summary>
    private async Task<int> InsertHeaderAsync(int vaultId, VaultSourceKind kind, int? sourceId)
    {
        await using var db = fixture.CreateContext();

        // Materialised as it stands: an INSERT cannot be composed into the subquery SingleAsync would wrap it in.
        var ids = await db
            .Database.SqlQuery<int>(
                $"""
                INSERT INTO [VaultTransactions] ([TenantId], [VaultId], [SourceKind], [SourceId], [OccurredAt], [Created])
                OUTPUT INSERTED.[Id] AS [Value]
                VALUES ({Tenant}, {vaultId}, {(int)kind}, {sourceId}, SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET())
                """
            )
            .ToListAsync();

        return ids.Single();
    }

    /// <summary>Writes one lira movement straight into the table, past the factory.</summary>
    private async Task InsertMovementAsync(int vaultId, int transactionId)
    {
        await using var db = fixture.CreateContext();

        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO [VaultMovements]
                ([TenantId], [VaultId], [VaultTransactionId], [Kind], [Currency], [Quantity], [MovementType],
                 [OccurredAt], [ActorFullName], [Created])
            VALUES
                ({Tenant}, {vaultId}, {transactionId}, {(int)ValuableKind.Cash}, {(int)SettlementUnit.TRY}, {100m},
                 {(int)VaultMovementType.Deposit}, SYSDATETIMEOFFSET(), {"Ayşe"}, SYSDATETIMEOFFSET())
            """
        );
    }

    /// <summary>After each test as well as before it: a drawer with history cannot be deleted.</summary>
    private async Task ClearAsync()
    {
        await using var db = fixture.CreateContext();

        await db.VaultMovements.ExecuteDeleteAsync();
        await db.VaultTransactions.ExecuteDeleteAsync();
    }

    private async Task WithAccountsAsync(Func<Accounts, Task> test)
    {
        var accounts = await SeedAccountsAsync();

        try
        {
            await test(accounts);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public Task AHandTypedTransaction_WithASource_IsRefused() =>
        WithAccountsAsync(async accounts =>
        {
            var refused = await Assert.ThrowsAnyAsync<DbException>(() =>
                InsertHeaderAsync(accounts.First, VaultSourceKind.Manual, sourceId: 12)
            );

            Assert.Contains(SourceCheck, refused.Message);
        });

    [RequiresDockerFact]
    public Task ASourcedTransaction_WithoutASource_IsRefused() =>
        WithAccountsAsync(async accounts =>
        {
            // Every kind but the hand-typed one names its source — a kind added later included.
            foreach (var kind in Enum.GetValues<VaultSourceKind>().Where(k => k != VaultSourceKind.Manual))
            {
                var refused = await Assert.ThrowsAnyAsync<DbException>(() =>
                    InsertHeaderAsync(accounts.First, kind, sourceId: null)
                );

                Assert.Contains(SourceCheck, refused.Message);
            }
        });

    [RequiresDockerFact]
    public Task TheShapesTheWritersUse_AreAccepted() =>
        WithAccountsAsync(async accounts =>
        {
            // Two hand-typed transactions on one drawer, and one source on each of two drawers — a
            // transfer's two ends.
            await InsertHeaderAsync(accounts.First, VaultSourceKind.Manual, sourceId: null);
            await InsertHeaderAsync(accounts.First, VaultSourceKind.Manual, sourceId: null);
            await InsertHeaderAsync(accounts.First, VaultSourceKind.VaultTransfer, sourceId: 12);
            await InsertHeaderAsync(accounts.Second, VaultSourceKind.VaultTransfer, sourceId: 12);

            // The same id under another kind is another source.
            await InsertHeaderAsync(accounts.First, VaultSourceKind.SaleDocument, sourceId: 12);

            await using var db = fixture.CreateContext();
            Assert.Equal(5, await db.VaultTransactions.CountAsync());
        });

    [RequiresDockerFact]
    public Task ASecondTransaction_ForOneSourceOnOneDrawer_IsRefused() =>
        WithAccountsAsync(async accounts =>
        {
            await InsertHeaderAsync(accounts.First, VaultSourceKind.SaleDocument, sourceId: 12);

            var refused = await Assert.ThrowsAnyAsync<DbException>(() =>
                InsertHeaderAsync(accounts.First, VaultSourceKind.SaleDocument, sourceId: 12)
            );

            Assert.Contains("IX_VaultTransactions_VaultId_SourceKind_SourceId", refused.Message);
        });

    [RequiresDockerFact]
    public Task AMovement_UnderAnotherDrawersTransaction_IsRefused() =>
        WithAccountsAsync(async accounts =>
        {
            var onFirst = await InsertHeaderAsync(accounts.First, VaultSourceKind.Manual, sourceId: null);

            // Its own drawer is fine; the other drawer would move one balance and list in another history.
            await InsertMovementAsync(accounts.First, onFirst);

            var refused = await Assert.ThrowsAnyAsync<DbException>(() =>
                InsertMovementAsync(accounts.Second, onFirst)
            );

            Assert.Contains("FK_VaultMovements_VaultTransactions_VaultTransactionId_VaultId", refused.Message);
        });
}
