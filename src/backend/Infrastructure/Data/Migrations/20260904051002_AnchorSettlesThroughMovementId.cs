using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AnchorSettlesThroughMovementId : Migration
    {
        /// <summary>
        /// Moves the replay cutoff from the clock to the ledger's own writing order.
        /// </summary>
        /// <remarks>
        /// <para><b>Why the timestamp could not stay.</b> An anchor was compared against a movement's
        /// <c>OccurredAt</c>, which is when the deal was struck and which the seller may type. A fiş
        /// entered on Monday for Saturday's sale falls before an anchor declared on Sunday while its
        /// quantity is already in the balance the anchor snapshotted - so the replay dropped it, the
        /// drawer kept it, and that valuable reported itself unreconciled from then on. The table is
        /// append-only, so nothing but a fresh declaration ever cleared it. See
        /// <c>VaultCostBasis.SettledThroughMovementId</c>.</para>
        ///
        /// <para><b>The backfill reproduces the old rule exactly</b>, so no existing position moves:
        /// each anchor is settled through the newest movement of its own valuable that the old
        /// comparison would have excluded - the last one at or before its <c>EffectiveAt</c>. An
        /// anchor with no movements behind it settles through zero, which is what "everything after
        /// it" means on an empty ledger.</para>
        ///
        /// <para>The four asset columns are matched null for null: three of them are null on any given
        /// valuable - scrap carries a karat and no currency, a coin a catalog id and neither - and a
        /// plain <c>=</c> between two nulls is UNKNOWN, which would leave every anchor matching
        /// nothing and settling through zero.</para>
        /// </remarks>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SettledThroughMovementId",
                table: "VaultCostBases",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.Sql(
                """
                UPDATE a
                SET a.SettledThroughMovementId = ISNULL((
                    SELECT MAX(m.Id)
                    FROM VaultMovements m
                    WHERE m.TenantId = a.TenantId
                      AND m.Kind = a.Kind
                      AND (m.Currency = a.Currency OR (m.Currency IS NULL AND a.Currency IS NULL))
                      AND (m.Purity = a.Purity OR (m.Purity IS NULL AND a.Purity IS NULL))
                      AND (m.GoldCoinId = a.GoldCoinId OR (m.GoldCoinId IS NULL AND a.GoldCoinId IS NULL))
                      AND m.OccurredAt <= a.EffectiveAt
                ), 0)
                FROM VaultCostBases a
                WHERE a.SettledThroughMovementId = 0;
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SettledThroughMovementId",
                table: "VaultCostBases");
        }
    }
}
