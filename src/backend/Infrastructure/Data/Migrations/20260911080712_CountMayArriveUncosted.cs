using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Two rules that named the wrong thing: a count that cannot be costed, and an index nothing
    /// seeks on.
    /// </summary>
    /// <remarks>
    /// <para><b>CK_VaultMovements_CostedWhenArriving now exempts a count adjustment (type 6).</b> A
    /// surplus enters at the average the drawer already holds, and a shop holding none of that
    /// valuable has no average - so VaultMovement.Adjust records null and means it. Demanding a
    /// figure refused the whole count sheet over a line nothing could cost, with no reachable cure:
    /// ResetVaultCostBasis will not name a cost for something the drawers do not hold, which is
    /// exactly the state the refused count was there to end. The position marks the valuable
    /// unsealed instead, which the screen already states. Arrivals that are not counts are unchanged
    /// - the rule this loosens is the one the application had already stopped being able to satisfy.
    /// </para>
    ///
    /// <para><b>The VaultCostBases index trades EffectiveAt for SettledThroughMovementId.</b> Its
    /// stated purpose was "the newest anchor for this valuable", and nothing asks that in SQL:
    /// VaultLedgerReads.LatestAnchorsAsync reads the tenant's handful of rows whole and orders them
    /// in memory, deliberately. The query that does seek is VaultPositionSeeder.Unsettled, a
    /// correlated EXISTS over the movement table, and it ranges on SettledThroughMovementId - which
    /// the index did not carry. Same width, same write cost, one query served instead of none.</para>
    /// </remarks>
    public partial class CountMayArriveUncosted : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(name: "CK_VaultMovements_CostedWhenArriving", table: "VaultMovements");

            migrationBuilder.DropIndex(
                name: "IX_VaultCostBases_TenantId_Kind_Currency_Purity_GoldCoinId_EffectiveAt",
                table: "VaultCostBases"
            );

            migrationBuilder.AddCheckConstraint(
                name: "CK_VaultMovements_CostedWhenArriving",
                table: "VaultMovements",
                sql: "[Quantity] <= 0 OR [CostBasisPureGold] IS NOT NULL OR ([SourceKind] = 2 OR [MovementType] = 10) OR [MovementType] = 6"
            );

            migrationBuilder.CreateIndex(
                name: "IX_VaultCostBases_TenantId_Kind_Currency_Purity_GoldCoinId_SettledThroughMovementId",
                table: "VaultCostBases",
                columns: new[] { "TenantId", "Kind", "Currency", "Purity", "GoldCoinId", "SettledThroughMovementId" }
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(name: "CK_VaultMovements_CostedWhenArriving", table: "VaultMovements");

            migrationBuilder.DropIndex(
                name: "IX_VaultCostBases_TenantId_Kind_Currency_Purity_GoldCoinId_SettledThroughMovementId",
                table: "VaultCostBases"
            );

            migrationBuilder.AddCheckConstraint(
                name: "CK_VaultMovements_CostedWhenArriving",
                table: "VaultMovements",
                sql: "[Quantity] <= 0 OR [CostBasisPureGold] IS NOT NULL OR ([SourceKind] = 2 OR [MovementType] = 10)"
            );

            migrationBuilder.CreateIndex(
                name: "IX_VaultCostBases_TenantId_Kind_Currency_Purity_GoldCoinId_EffectiveAt",
                table: "VaultCostBases",
                columns: new[] { "TenantId", "Kind", "Currency", "Purity", "GoldCoinId", "EffectiveAt" }
            );
        }
    }
}
