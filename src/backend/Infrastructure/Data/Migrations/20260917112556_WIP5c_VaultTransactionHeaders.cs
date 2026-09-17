using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Every drawer transaction gets a header row, and a movement points at its header instead of naming its source.
    /// </summary>
    /// <remarks>
    /// <para>Hand-written. The scaffolder read the change as a rename of <c>VaultMovements.SourceKind</c> to
    /// <c>VaultTransactionId</c> — both non-null ints — which would have turned every source kind into a foreign key
    /// value. Instead the headers are built from the movements, each movement is linked, and only then do the
    /// movement's source columns go.</para>
    ///
    /// <para><b>Exact on a populated database.</b> One header per (tenant, drawer, kind, source) at the earliest of
    /// that group's movements; one header per hand-typed movement, linked 1:1 through a temporary source id equal to
    /// the movement's own id (unique, and under kind 0, which no sourced header has); one header for every fiş on its
    /// register drawer that moved nothing there. The old check constraint guarantees the shape the grouping relies on
    /// while it runs. Anything left unlinked stops the migration.</para>
    ///
    /// <para>Every data statement is wrapped in <c>EXEC</c>, so an idempotent script does not fail to compile on a
    /// column this migration adds or drops.</para>
    ///
    /// <para><see cref="Down"/> is exact: the old source columns are read back off the headers (a hand-typed header
    /// gives kind 0 and no id), and the headers of fişler that moved nothing — which the old model had no row
    /// for — go with the table.</para>
    /// </remarks>
    public partial class WIP5c_VaultTransactionHeaders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. The header table. Its source check comes last: the hand-typed headers carry a temporary source id
            //    until they are linked.
            migrationBuilder.CreateTable(
                name: "VaultTransactions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    VaultId = table.Column<int>(type: "int", nullable: false),
                    SourceKind = table.Column<int>(type: "int", nullable: false),
                    SourceId = table.Column<int>(type: "int", nullable: true),
                    OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VaultTransactions", x => x.Id);
                    table.UniqueConstraint("AK_VaultTransactions_Id_VaultId", x => new { x.Id, x.VaultId });
                    table.ForeignKey(
                        name: "FK_VaultTransactions_Vaults_VaultId",
                        column: x => x.VaultId,
                        principalTable: "Vaults",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            // 2. The movement's link, empty until every movement has a header.
            migrationBuilder.AddColumn<int>(
                name: "VaultTransactionId",
                table: "VaultMovements",
                type: "int",
                nullable: true);

            // 3. A header per sourced group: the drawer's earliest movement of it is its time, and the first movement
            //    written for it says when and by whom it was opened.
            migrationBuilder.Sql(
                """
                EXEC(N'
                INSERT INTO [VaultTransactions] ([TenantId], [VaultId], [SourceKind], [SourceId], [OccurredAt], [Created], [CreatedBy])
                SELECT [g].[TenantId], [g].[VaultId], [g].[SourceKind], [g].[SourceId], [g].[OccurredAt], [f].[Created], [f].[CreatedBy]
                FROM (
                    SELECT [TenantId], [VaultId], [SourceKind], [SourceId], MIN([OccurredAt]) AS [OccurredAt]
                    FROM [VaultMovements]
                    WHERE [SourceId] IS NOT NULL
                    GROUP BY [TenantId], [VaultId], [SourceKind], [SourceId]
                ) AS [g]
                CROSS APPLY (
                    SELECT TOP (1) [m].[Created], [m].[CreatedBy]
                    FROM [VaultMovements] AS [m]
                    WHERE [m].[TenantId] = [g].[TenantId] AND [m].[VaultId] = [g].[VaultId]
                        AND [m].[SourceKind] = [g].[SourceKind] AND [m].[SourceId] = [g].[SourceId]
                    ORDER BY [m].[Id]
                ) AS [f];
                ')
                """);

            // 4. A header per hand-typed movement, carrying the movement's id as a temporary source so the two can be
            //    joined 1:1 — a movement id is unique, and no sourced header has kind 0.
            migrationBuilder.Sql(
                """
                EXEC(N'
                INSERT INTO [VaultTransactions] ([TenantId], [VaultId], [SourceKind], [SourceId], [OccurredAt], [Created], [CreatedBy])
                SELECT [TenantId], [VaultId], 0, [Id], [OccurredAt], [Created], [CreatedBy]
                FROM [VaultMovements]
                WHERE [SourceId] IS NULL;
                ')
                """);

            // 5. A header for every fiş on the drawer it was rung on, where it moved nothing — paid wholly by card.
            migrationBuilder.Sql(
                """
                EXEC(N'
                INSERT INTO [VaultTransactions] ([TenantId], [VaultId], [SourceKind], [SourceId], [OccurredAt], [Created], [CreatedBy])
                SELECT [d].[TenantId], [d].[VaultId], 1, [d].[Id], [d].[OccurredAt], [d].[Created], [d].[CreatedBy]
                FROM [SaleDocuments] AS [d]
                WHERE [d].[Status] IN (1, 2)
                    AND NOT EXISTS (
                        SELECT 1 FROM [VaultTransactions] AS [t]
                        WHERE [t].[VaultId] = [d].[VaultId] AND [t].[SourceKind] = 1 AND [t].[SourceId] = [d].[Id]);
                ')
                """);

            // 6. Link every movement: a sourced one to its group's header, a hand-typed one to its own. Then the
            //    hand-typed headers lose their temporary source, and anything left unlinked stops the migration.
            migrationBuilder.Sql(
                """
                EXEC(N'
                UPDATE [m] SET [m].[VaultTransactionId] = [t].[Id]
                FROM [VaultMovements] AS [m]
                INNER JOIN [VaultTransactions] AS [t]
                    ON [t].[TenantId] = [m].[TenantId] AND [t].[VaultId] = [m].[VaultId]
                    AND [t].[SourceKind] = [m].[SourceKind] AND [t].[SourceId] = [m].[SourceId]
                WHERE [m].[SourceId] IS NOT NULL;

                UPDATE [m] SET [m].[VaultTransactionId] = [t].[Id]
                FROM [VaultMovements] AS [m]
                INNER JOIN [VaultTransactions] AS [t]
                    ON [t].[SourceKind] = 0 AND [t].[SourceId] = [m].[Id] AND [t].[VaultId] = [m].[VaultId]
                WHERE [m].[SourceId] IS NULL;

                UPDATE [VaultTransactions] SET [SourceId] = NULL WHERE [SourceKind] = 0;

                IF EXISTS (SELECT 1 FROM [VaultMovements] WHERE [VaultTransactionId] IS NULL)
                    THROW 50000, ''WIP5c_VaultTransactionHeaders: a vault movement has no transaction.'', 1;
                ')
                """);

            migrationBuilder.AlterColumn<int>(
                name: "VaultTransactionId",
                table: "VaultMovements",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            // 7. The movement's source goes, with everything that read it.
            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_TenantId_SourceKind_SourceId",
                table: "VaultMovements");

            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_VaultId_Kind_Currency_Purity_GoldCoinId_OccurredAt_Id",
                table: "VaultMovements");

            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_VaultId_OccurredAt_Id",
                table: "VaultMovements");

            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_VaultId_SourceKind_SourceId_OccurredAt",
                table: "VaultMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_VaultMovements_ManualHasNoSource",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "SourceId",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "SourceKind",
                table: "VaultMovements");

            // 8. The header's rules and indexes, the movements' new indexes, and the link as a foreign key.
            migrationBuilder.AddCheckConstraint(
                name: "CK_VaultTransactions_ManualHasNoSource",
                table: "VaultTransactions",
                sql: "([SourceKind] = 0 AND [SourceId] IS NULL) OR ([SourceKind] <> 0 AND [SourceId] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_VaultTransactions_SourceKind_SourceId",
                table: "VaultTransactions",
                columns: new[] { "SourceKind", "SourceId" },
                filter: "[SourceId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_VaultTransactions_TenantId",
                table: "VaultTransactions",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_VaultTransactions_VaultId_OccurredAt_Id",
                table: "VaultTransactions",
                columns: new[] { "VaultId", "OccurredAt", "Id" })
                .Annotation("SqlServer:Include", new[] { "SourceKind", "SourceId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_VaultTransactions_VaultId_SourceKind_SourceId",
                table: "VaultTransactions",
                columns: new[] { "VaultId", "SourceKind", "SourceId" },
                unique: true,
                filter: "[SourceId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_VaultMovements_VaultId_Kind_Currency_Purity_GoldCoinId_OccurredAt_Id",
                table: "VaultMovements",
                columns: new[] { "VaultId", "Kind", "Currency", "Purity", "GoldCoinId", "OccurredAt", "Id" })
                .Annotation("SqlServer:Include", new[] { "VaultTransactionId", "MovementType", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_VaultMovements_VaultId_MovementType_OccurredAt_Id",
                table: "VaultMovements",
                columns: new[] { "VaultId", "MovementType", "OccurredAt", "Id" })
                .Annotation("SqlServer:Include", new[] { "VaultTransactionId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_VaultMovements_VaultId_OccurredAt_Id",
                table: "VaultMovements",
                columns: new[] { "VaultId", "OccurredAt", "Id" })
                .Annotation("SqlServer:Include", new[] { "VaultTransactionId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_VaultMovements_VaultTransactionId_VaultId",
                table: "VaultMovements",
                columns: new[] { "VaultTransactionId", "VaultId" });

            migrationBuilder.AddForeignKey(
                name: "FK_VaultMovements_VaultTransactions_VaultTransactionId_VaultId",
                table: "VaultMovements",
                columns: new[] { "VaultTransactionId", "VaultId" },
                principalTable: "VaultTransactions",
                principalColumns: new[] { "Id", "VaultId" },
                onDelete: ReferentialAction.Restrict);

            // 9. The fiş index the old history read, back to its own shape.
            migrationBuilder.DropIndex(
                name: "IX_SaleDocuments_VaultId_OccurredAt",
                table: "SaleDocuments");

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocuments_VaultId_OccurredAt",
                table: "SaleDocuments",
                columns: new[] { "VaultId", "OccurredAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_VaultMovements_VaultTransactions_VaultTransactionId_VaultId",
                table: "VaultMovements");

            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_VaultId_Kind_Currency_Purity_GoldCoinId_OccurredAt_Id",
                table: "VaultMovements");

            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_VaultId_MovementType_OccurredAt_Id",
                table: "VaultMovements");

            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_VaultId_OccurredAt_Id",
                table: "VaultMovements");

            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_VaultTransactionId_VaultId",
                table: "VaultMovements");

            // The movement's source, read back off its header.
            migrationBuilder.AddColumn<int>(
                name: "SourceKind",
                table: "VaultMovements",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SourceId",
                table: "VaultMovements",
                type: "int",
                nullable: true);

            migrationBuilder.Sql(
                """
                EXEC(N'
                UPDATE [m] SET [m].[SourceKind] = [t].[SourceKind], [m].[SourceId] = [t].[SourceId]
                FROM [VaultMovements] AS [m]
                INNER JOIN [VaultTransactions] AS [t] ON [t].[Id] = [m].[VaultTransactionId];
                ')
                """);

            migrationBuilder.AlterColumn<int>(
                name: "SourceKind",
                table: "VaultMovements",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.DropColumn(
                name: "VaultTransactionId",
                table: "VaultMovements");

            migrationBuilder.DropTable(
                name: "VaultTransactions");

            migrationBuilder.AddCheckConstraint(
                name: "CK_VaultMovements_ManualHasNoSource",
                table: "VaultMovements",
                sql: "([SourceKind] = 0 AND [SourceId] IS NULL) OR ([SourceKind] <> 0 AND [SourceId] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_VaultMovements_TenantId_SourceKind_SourceId",
                table: "VaultMovements",
                columns: new[] { "TenantId", "SourceKind", "SourceId" },
                filter: "[SourceId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_VaultMovements_VaultId_Kind_Currency_Purity_GoldCoinId_OccurredAt_Id",
                table: "VaultMovements",
                columns: new[] { "VaultId", "Kind", "Currency", "Purity", "GoldCoinId", "OccurredAt", "Id" })
                .Annotation("SqlServer:Include", new[] { "SourceKind", "SourceId", "MovementType", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_VaultMovements_VaultId_OccurredAt_Id",
                table: "VaultMovements",
                columns: new[] { "VaultId", "OccurredAt", "Id" })
                .Annotation("SqlServer:Include", new[] { "SourceId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_VaultMovements_VaultId_SourceKind_SourceId_OccurredAt",
                table: "VaultMovements",
                columns: new[] { "VaultId", "SourceKind", "SourceId", "OccurredAt" })
                .Annotation("SqlServer:Include", new[] { "MovementType", "Kind", "Currency", "Purity", "GoldCoinId", "TenantId" });

            migrationBuilder.DropIndex(
                name: "IX_SaleDocuments_VaultId_OccurredAt",
                table: "SaleDocuments");

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocuments_VaultId_OccurredAt",
                table: "SaleDocuments",
                columns: new[] { "VaultId", "OccurredAt" })
                .Annotation("SqlServer:Include", new[] { "TenantId" });
        }
    }
}
