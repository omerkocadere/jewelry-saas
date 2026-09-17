using System.Data.Common;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// A hand-typed movement has no source and every other movement has one — held by the database.
/// </summary>
/// <remarks>
/// <para>A drawer's history groups movements by <c>(SourceKind, SourceId)</c>, with a hand-typed row
/// as a transaction of its own. A row that broke the pair — a source on a hand-typed row, none on a
/// transfer — would be counted under one key by the page query and looked for under another by the
/// handler, and drawn as a block with no legs. <c>VaultMovement.Create</c> refuses both shapes; these
/// tests go around it, with plain SQL, to pin that the table refuses them too.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class VaultMovementSourceConstraintTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    private const string Constraint = "CK_VaultMovements_ManualHasNoSource";

    private async Task<int> SeedAccountAsync()
    {
        await using var db = fixture.CreateContext();

        await db.VaultMovements.ExecuteDeleteAsync();
        await db.VaultTransfers.ExecuteDeleteAsync();
        await db.SaleDocuments.ExecuteDeleteAsync();
        await db.VaultBalances.ExecuteDeleteAsync();
        await db.Vaults.ExecuteDeleteAsync();

        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        // A bank account needs no store, and the rule is the same for every vault.
        var account = Vault.OpenBankAccount("Garanti POS", SettlementUnit.TRY);
        account.TenantId = Tenant;
        db.Vaults.Add(account);
        await db.SaveChangesAsync();

        return account.Id;
    }

    /// <summary>Writes one lira movement straight into the table, past the factory.</summary>
    private async Task InsertAsync(int vaultId, VaultSourceKind kind, int? sourceId)
    {
        await using var db = fixture.CreateContext();

        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO [VaultMovements]
                ([TenantId], [VaultId], [Kind], [Currency], [Quantity], [MovementType], [SourceKind], [SourceId],
                 [OccurredAt], [ActorFullName], [Created])
            VALUES
                ({Tenant}, {vaultId}, {(int)ValuableKind.Cash}, {(int)SettlementUnit.TRY}, {100m},
                 {(int)VaultMovementType.Deposit}, {(int)kind}, {sourceId}, SYSDATETIMEOFFSET(), {"Ayşe"},
                 SYSDATETIMEOFFSET())
            """
        );
    }

    private async Task ClearAsync()
    {
        await using var db = fixture.CreateContext();

        await db.VaultMovements.ExecuteDeleteAsync();
    }

    [RequiresDockerFact]
    public async Task AHandTypedRow_WithASource_IsRefused()
    {
        var vaultId = await SeedAccountAsync();

        try
        {
            var refused = await Assert.ThrowsAnyAsync<DbException>(
                () => InsertAsync(vaultId, VaultSourceKind.Manual, sourceId: 12)
            );

            Assert.Contains(Constraint, refused.Message);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task ASourcedRow_WithoutASource_IsRefused()
    {
        var vaultId = await SeedAccountAsync();

        try
        {
            // Every kind but the hand-typed one names its source — a kind added later included.
            foreach (var kind in Enum.GetValues<VaultSourceKind>().Where(k => k != VaultSourceKind.Manual))
            {
                var refused = await Assert.ThrowsAnyAsync<DbException>(() => InsertAsync(vaultId, kind, sourceId: null));

                Assert.Contains(Constraint, refused.Message);
            }
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task TheTwoShapesTheWritersUse_AreAccepted()
    {
        var vaultId = await SeedAccountAsync();

        try
        {
            await InsertAsync(vaultId, VaultSourceKind.Manual, sourceId: null);
            await InsertAsync(vaultId, VaultSourceKind.VaultTransfer, sourceId: 12);

            await using var db = fixture.CreateContext();
            Assert.Equal(2, await db.VaultMovements.CountAsync(m => m.VaultId == vaultId));
        }
        finally
        {
            await ClearAsync();
        }
    }
}
