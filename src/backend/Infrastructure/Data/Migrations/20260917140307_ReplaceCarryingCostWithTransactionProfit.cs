using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Replaces the carrying-cost model with transaction profit: a fiş earns the has difference of what
    /// crossed it, a drawer keeps no cost basis, and every drawer transaction gets a header row.
    /// </summary>
    /// <remarks>
    /// <para><b>Hand-reviewed, and partly hand-written.</b> The scaffolder read three changes as renames that
    /// would have carried wrong data forward: <c>VaultMovements.SourceKind</c> → <c>VaultTransactionId</c>
    /// (a source kind is not a foreign key value), and the old has columns on fiş lines and tenders →
    /// <c>FineValue</c> (a label target and a typed amount over a rate are not what a leg landed as). Those
    /// are explicit steps below. The one rename kept, <c>VaultCountLines.AppliedDifference</c> →
    /// <c>Difference</c>, is the same figure under the name the model now gives it.</para>
    ///
    /// <para><b>Data, in the order the steps need it.</b></para>
    /// <list type="number">
    /// <item>Rows naming scrap silver go first, from every table that stores a valuable, so nothing below
    /// builds a header or a kind on them. Deleted rather than converted: the kind is gone from the model and
    /// nothing honest takes its place — booking 925 hurda as a 999 bar would put metal in a drawer that
    /// never held it. The cost tables are dropped whole instead.</item>
    /// <item>The old movement checks go before any movement is rewritten: one of them exempted count
    /// adjustments by type.</item>
    /// <item>A count adjustment (type 6) becomes a deposit (8) or a withdrawal (9) by the sign of its
    /// quantity, keeping everything else. A count now records a difference and moves nothing, and the
    /// admin corrects a real shortage by hand — which is what these rows become. Deleting them instead
    /// would leave every balance disagreeing with the sum of its drawer's history.</item>
    /// <item>Headers are built from the movements while the movements still name their source: one per
    /// (tenant, drawer, kind, source) at the earliest of that group's times, one per hand-typed movement,
    /// and one for every fiş on its register drawer where it moved nothing there (paid wholly by card).
    /// The source pairing — and that a sourced id names a saved source — is checked first, and every step
    /// names its own predicate, so nothing relies on a constraint the old schema never had. The one-header-
    /// per-source index goes on as soon as the movement-built headers exist, so a duplicate stops the
    /// migration early and the card-only step seeks it. Anything left unlinked stops the migration.</item>
    /// <item>Every existing fiş is marked uncomputed — none carries its legs' has values — and gets the
    /// kind its legs agree on. A fiş whose legs disagree (the old counter allowed it) stays gold, which is
    /// what a fiş with no metal is; its profit is unknown either way.</item>
    /// <item>A coin's has figure is filled from its assay until <c>GoldCoinSeeder</c> writes the market
    /// figure on the next start; a row the catalog no longer lists keeps the assay rather than zero. A
    /// scrap row's has milyem starts at its buying milyem, so no shop is handed a margin on stock it
    /// already owns. The percentage coin margins are dropped: they are not convertible into has
    /// multipliers.</item>
    /// <item>A counted line of a closed count that came out even held no figure in the old model and holds
    /// zero in this one.</item>
    /// </list>
    ///
    /// <para>Every data statement is wrapped in <c>EXEC</c>, so an idempotent script does not fail to
    /// compile on a column this migration adds or drops. EF Core runs the whole migration in one
    /// transaction: a failed guard leaves the database exactly as it was.</para>
    ///
    /// <para><b>The provider's coin quotes stay in <c>ExchangeRates</c>.</b> Their codes are gone from
    /// <c>CurrencyCode</c>, but every read of the table filters by the names the enum still has, in SQL,
    /// so the rows are dead weight rather than a fault. Deleting them here would hold an exclusive lock on a
    /// table the counter reads for the whole migration, so this migration does not touch the table; the rows
    /// are removed outside it.</para>
    ///
    /// <para><b>Not reversible.</b> The cost bases, positions, percentage margins, provider symbols on coins,
    /// scrap-silver rows and the fiş profit columns are dropped with their data, and the old arrival check
    /// cannot be re-created over arrivals that no longer carry a cost. <see cref="Down"/> refuses rather than
    /// leave a schema that claims to be the old one.</para>
    /// </remarks>
    public partial class ReplaceCarryingCostWithTransactionProfit : Migration
    {
        /// <summary><c>ValuableKind</c> 5, retired. Literals throughout: a migration records what the database
        /// was told and must not move when an enum does.</summary>
        private const int ScrapSilverKind = 5;

        /// <summary><c>TenderKind</c> 7, retired.</summary>
        private const int ScrapSilverTender = 7;

        /// <summary>The silver purities (<c>Karat</c> 800–999) as stored.</summary>
        private const string SilverPurities = "800, 835, 925, 999";

        /// <summary>Every table that persists a valuable as columns and outlives this migration.</summary>
        private static readonly string[] ValuableTables =
        [
            "SaleDocumentItems",
            "VaultBalances",
            "VaultCountLines",
            "VaultMovements",
            "VaultTransferItems",
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ── 1. Scrap silver ───────────────────────────────────────────────────────────────────────
            foreach (var table in ValuableTables)
                Exec(migrationBuilder, $"DELETE FROM [{table}] WHERE [Kind] = {ScrapSilverKind};");

            Exec(
                migrationBuilder,
                $"DELETE FROM [SaleDocumentTenders] "
                    + $"WHERE [TenderKind] = {ScrapSilverTender} OR [Kind] = {ScrapSilverKind};"
            );

            Exec(migrationBuilder, $"DELETE FROM [TenantScrapRates] WHERE [Purity] IN ({SilverPurities});");

            // ── 2. The carrying-cost model ────────────────────────────────────────────────────────────
            migrationBuilder.DropTable(
                name: "TenantCoinMargins");

            migrationBuilder.DropTable(
                name: "VaultAssetPositions");

            migrationBuilder.DropTable(
                name: "VaultCostBases");

            migrationBuilder.DropCheckConstraint(
                name: "CK_VaultMovements_CostedWhenArriving",
                table: "VaultMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_VaultMovements_ValuedWhenPriced",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "Amount",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "CostBasisPureGold",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "PureGoldRate",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "PureGoldRateSource",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "PureGoldValue",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "RealizedProfitPureGold",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "UnitPrice",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "ValuationCurrency",
                table: "VaultMovements");

            // ── 3. Count adjustments become the hand correction they now are ──────────────────────────
            // Quantity is signed and never zero (the old VaultMovement.Create refused zero), so the sign
            // alone says which way the drawer moved.
            Exec(
                migrationBuilder,
                """
                UPDATE [VaultMovements]
                SET [MovementType] = CASE WHEN [Quantity] > 0 THEN 8 ELSE 9 END
                WHERE [MovementType] = 6;
                """
            );

            // ── 4. Transaction headers ────────────────────────────────────────────────────────────────
            // 4a. The pairing every step below relies on: a hand-typed movement names no source, and a
            //     sourced one names a saved source. The old schema never enforced it. A sourced id of zero or
            //     below — a source posted before it was saved — would put every such movement on a drawer
            //     under one shared header, so it stops the migration as well.
            Exec(
                migrationBuilder,
                """
                IF EXISTS (
                    SELECT 1 FROM [VaultMovements]
                    WHERE ([SourceKind] = 0 AND [SourceId] IS NOT NULL)
                        OR ([SourceKind] <> 0 AND [SourceId] IS NULL))
                    THROW 50000, 'ReplaceCarryingCostWithTransactionProfit: a vault movement pairs its source kind and source id wrongly.', 1;

                IF EXISTS (SELECT 1 FROM [VaultMovements] WHERE [SourceKind] <> 0 AND [SourceId] <= 0)
                    THROW 50000, 'ReplaceCarryingCostWithTransactionProfit: a sourced vault movement names no saved source.', 1;
                """
            );

            // 4b. The header table. Its source check comes after the links: a hand-typed header carries a
            //     temporary source id until its movement points at it.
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

            migrationBuilder.AddColumn<int>(
                name: "VaultTransactionId",
                table: "VaultMovements",
                type: "int",
                nullable: true);

            // 4c. One header per sourced group on a drawer: the group's earliest movement is its time — a
            //     cancellation keeps the fiş's own time — and its first-written movement says when and by
            //     whom it was opened.
            Exec(
                migrationBuilder,
                """
                INSERT INTO [VaultTransactions] ([TenantId], [VaultId], [SourceKind], [SourceId], [OccurredAt], [Created], [CreatedBy])
                SELECT [g].[TenantId], [g].[VaultId], [g].[SourceKind], [g].[SourceId], [g].[OccurredAt], [f].[Created], [f].[CreatedBy]
                FROM (
                    SELECT [TenantId], [VaultId], [SourceKind], [SourceId], MIN([OccurredAt]) AS [OccurredAt]
                    FROM [VaultMovements]
                    WHERE [SourceKind] <> 0
                    GROUP BY [TenantId], [VaultId], [SourceKind], [SourceId]
                ) AS [g]
                CROSS APPLY (
                    SELECT TOP (1) [m].[Created], [m].[CreatedBy]
                    FROM [VaultMovements] AS [m]
                    WHERE [m].[TenantId] = [g].[TenantId] AND [m].[VaultId] = [g].[VaultId]
                        AND [m].[SourceKind] = [g].[SourceKind] AND [m].[SourceId] = [g].[SourceId]
                    ORDER BY [m].[Id]
                ) AS [f];
                """
            );

            // 4d. One header per hand-typed movement, carrying the movement's own id as a temporary source
            //     so the two join 1:1: a movement id is unique, and no sourced header has kind 0.
            Exec(
                migrationBuilder,
                """
                INSERT INTO [VaultTransactions] ([TenantId], [VaultId], [SourceKind], [SourceId], [OccurredAt], [Created], [CreatedBy])
                SELECT [TenantId], [VaultId], 0, [Id], [OccurredAt], [Created], [CreatedBy]
                FROM [VaultMovements]
                WHERE [SourceKind] = 0;
                """
            );

            // One header per source on a drawer, enforced as soon as the movement-built headers exist: a
            // duplicate fails here rather than after the links, and the card-only step below seeks this index
            // instead of scanning the headers. The hand-typed headers pass through it too — each carries its
            // own movement's id under kind 0 until 4f clears it, which the filter then leaves out.
            migrationBuilder.CreateIndex(
                name: "IX_VaultTransactions_VaultId_SourceKind_SourceId",
                table: "VaultTransactions",
                columns: new[] { "VaultId", "SourceKind", "SourceId" },
                unique: true,
                filter: "[SourceId] IS NOT NULL");

            // 4e. A header for every fiş on the drawer it was rung on, where it moved nothing there.
            Exec(
                migrationBuilder,
                """
                INSERT INTO [VaultTransactions] ([TenantId], [VaultId], [SourceKind], [SourceId], [OccurredAt], [Created], [CreatedBy])
                SELECT [d].[TenantId], [d].[VaultId], 1, [d].[Id], [d].[OccurredAt], [d].[Created], [d].[CreatedBy]
                FROM [SaleDocuments] AS [d]
                WHERE [d].[Status] IN (1, 2)
                    AND NOT EXISTS (
                        SELECT 1 FROM [VaultTransactions] AS [t]
                        WHERE [t].[VaultId] = [d].[VaultId] AND [t].[SourceKind] = 1 AND [t].[SourceId] = [d].[Id]);
                """
            );

            // 4f. Link every movement: a sourced one to its group's header, a hand-typed one to its own. Then
            //     the hand-typed headers lose their temporary source, and an unlinked movement stops it all.
            Exec(
                migrationBuilder,
                """
                UPDATE [m] SET [m].[VaultTransactionId] = [t].[Id]
                FROM [VaultMovements] AS [m]
                INNER JOIN [VaultTransactions] AS [t]
                    ON [t].[TenantId] = [m].[TenantId] AND [t].[VaultId] = [m].[VaultId]
                    AND [t].[SourceKind] = [m].[SourceKind] AND [t].[SourceId] = [m].[SourceId]
                WHERE [m].[SourceKind] <> 0;

                UPDATE [m] SET [m].[VaultTransactionId] = [t].[Id]
                FROM [VaultMovements] AS [m]
                INNER JOIN [VaultTransactions] AS [t]
                    ON [t].[SourceKind] = 0 AND [t].[SourceId] = [m].[Id] AND [t].[VaultId] = [m].[VaultId]
                WHERE [m].[SourceKind] = 0;

                UPDATE [VaultTransactions] SET [SourceId] = NULL WHERE [SourceKind] = 0;

                IF EXISTS (SELECT 1 FROM [VaultMovements] WHERE [VaultTransactionId] IS NULL)
                    THROW 50000, 'ReplaceCarryingCostWithTransactionProfit: a vault movement has no transaction.', 1;
                """
            );

            migrationBuilder.AlterColumn<int>(
                name: "VaultTransactionId",
                table: "VaultMovements",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            // 4g. The movement's source goes, with the indexes that read or carried it.
            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_TenantId_SourceKind_SourceId",
                table: "VaultMovements");

            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_VaultId_Kind_Currency_Purity_GoldCoinId_OccurredAt_Id",
                table: "VaultMovements");

            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_VaultId_OccurredAt_Id",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "SourceId",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "SourceKind",
                table: "VaultMovements");

            // 4h. The header's rule and remaining indexes, the movements' new indexes, and the link as a foreign
            //     key. A movement under another drawer's header fails here, loudly.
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

            // ── 5. What a fiş earned ──────────────────────────────────────────────────────────────────
            migrationBuilder.DropColumn(
                name: "CostPureGold",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "DrawerProfitPureGold",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "FinenessSurplusPureGold",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "ItemProfitPureGold",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "RealizedPureGold",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "TargetPureGold",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "TenderProfitPureGold",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "UncostedLineCount",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "CostPureGoldGrams",
                table: "SaleDocumentItems");

            migrationBuilder.DropColumn(
                name: "ProfitPureGoldGrams",
                table: "SaleDocumentItems");

            migrationBuilder.DropColumn(
                name: "RealizedPureGoldGrams",
                table: "SaleDocumentItems");

            // Dropped, not renamed to FineValue: a label target is not a has value, and the old tender
            // figure was the typed amount over the gold rate rather than what landed. Every existing fiş is
            // marked uncomputed below, so its legs carry no has value at all.
            migrationBuilder.DropColumn(
                name: "TargetPureGoldGrams",
                table: "SaleDocumentItems");

            migrationBuilder.DropColumn(
                name: "PureGoldValue",
                table: "SaleDocumentTenders");

            migrationBuilder.DropColumn(
                name: "ProfitPureGoldGrams",
                table: "SaleDocumentTenders");

            migrationBuilder.AddColumn<decimal>(
                name: "FineValue",
                table: "SaleDocumentItems",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "FineValue",
                table: "SaleDocumentTenders",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CostAmount",
                table: "SaleDocumentItems",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CostCurrency",
                table: "SaleDocumentItems",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Profit",
                table: "SaleDocumentItems",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CurrentAccountFineValue",
                table: "SaleDocuments",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsProfitUncomputed",
                table: "SaleDocuments",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "SaleDocuments",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<decimal>(
                name: "PureSilverRate",
                table: "SaleDocuments",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            // Every fiş written before this model carries none of its legs' has values, so none has a profit
            // figure — said out loud rather than left reading as zero.
            Exec(migrationBuilder, "UPDATE [SaleDocuments] SET [IsProfitUncomputed] = 1;");

            // The kind every leg agrees on, by SaleKinds' rules: a barcoded piece by its pricing mode and metal
            // (FixedCost 1 → 3; GramBased 0 with Gold 0 → 1, Silver 1 → 2), a valuable by its kind (coin,
            // scrap gold, gold bar → 1; silver bar → 2), a tender by its kind (4, 5, 6 → 1; 8 → 2), and a
            // residual carried in grams by its unit (10 → 1, 11 → 2). Money says nothing. No constraint, or
            // constraints that disagree, leave the column's gold.
            Exec(
                migrationBuilder,
                """
                UPDATE [d] SET [d].[Kind] = [k].[Kind]
                FROM [SaleDocuments] AS [d]
                CROSS APPLY (
                    SELECT MIN([c].[Kind]) AS [Kind], COUNT(DISTINCT [c].[Kind]) AS [Kinds]
                    FROM (
                        SELECT CASE
                                WHEN [p].[PricingMode] = 1 THEN 3
                                WHEN [p].[PricingMode] = 0 AND [p].[MetalType] = 0 THEN 1
                                WHEN [p].[PricingMode] = 0 AND [p].[MetalType] = 1 THEN 2
                            END AS [Kind]
                        FROM [SaleDocumentItems] AS [i]
                        INNER JOIN [Products] AS [p] ON [p].[Id] = [i].[ProductId]
                        WHERE [i].[SaleDocumentId] = [d].[Id]
                        UNION ALL
                        SELECT CASE WHEN [i].[Kind] IN (2, 3, 4) THEN 1 WHEN [i].[Kind] = 6 THEN 2 END
                        FROM [SaleDocumentItems] AS [i]
                        WHERE [i].[SaleDocumentId] = [d].[Id] AND [i].[ProductId] IS NULL
                        UNION ALL
                        SELECT CASE WHEN [t].[TenderKind] IN (4, 5, 6) THEN 1 WHEN [t].[TenderKind] = 8 THEN 2 END
                        FROM [SaleDocumentTenders] AS [t]
                        WHERE [t].[SaleDocumentId] = [d].[Id]
                        UNION ALL
                        SELECT CASE [d].[CurrentAccountUnit] WHEN 10 THEN 1 WHEN 11 THEN 2 END
                        WHERE [d].[CurrentAccountUnitAmount] <> 0
                    ) AS [c]
                    WHERE [c].[Kind] IS NOT NULL
                ) AS [k]
                WHERE [k].[Kinds] = 1;
                """
            );

            migrationBuilder.CreateTable(
                name: "SaleDocumentProfits",
                columns: table => new
                {
                    Unit = table.Column<int>(type: "int", nullable: false),
                    SaleDocumentId = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SaleDocumentProfits", x => new { x.SaleDocumentId, x.Unit });
                    table.ForeignKey(
                        name: "FK_SaleDocumentProfits_SaleDocuments_SaleDocumentId",
                        column: x => x.SaleDocumentId,
                        principalTable: "SaleDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            // ── 6. Sarrafiye and scrap on has multipliers ─────────────────────────────────────────────
            migrationBuilder.DropColumn(
                name: "RateSymbol",
                table: "GoldCoins");

            migrationBuilder.AddColumn<decimal>(
                name: "PureGoldGrams",
                table: "GoldCoins",
                type: "decimal(9,3)",
                precision: 9,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            Exec(migrationBuilder, "UPDATE [GoldCoins] SET [PureGoldGrams] = ROUND([GramWeight] * [Fineness], 3);");

            migrationBuilder.AddColumn<decimal>(
                name: "PureFineness",
                table: "TenantScrapRates",
                type: "decimal(6,4)",
                precision: 6,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            Exec(migrationBuilder, "UPDATE [TenantScrapRates] SET [PureFineness] = [BuyFineness];");

            migrationBuilder.CreateTable(
                name: "TenantCoinRates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    GoldCoinId = table.Column<int>(type: "int", nullable: false),
                    PureGoldGrams = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: false),
                    BuyPureGoldGrams = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: false),
                    SellPureGoldGrams = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantCoinRates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TenantCoinRates_GoldCoins_GoldCoinId",
                        column: x => x.GoldCoinId,
                        principalTable: "GoldCoins",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TenantCoinRates_GoldCoinId",
                table: "TenantCoinRates",
                column: "GoldCoinId");

            migrationBuilder.CreateIndex(
                name: "IX_TenantCoinRates_TenantId_GoldCoinId",
                table: "TenantCoinRates",
                columns: new[] { "TenantId", "GoldCoinId" },
                unique: true);

            // ── 7. A count records its difference and moves nothing ───────────────────────────────────
            migrationBuilder.RenameColumn(
                name: "AppliedDifference",
                table: "VaultCountLines",
                newName: "Difference");

            // The old sheet stored nothing for a counted line that came out even; the model now stores zero
            // there and keeps null for a line nobody counted. Closed sheets only (VaultCountStatus 2): an open
            // sheet has no difference yet.
            Exec(
                migrationBuilder,
                """
                UPDATE [l] SET [l].[Difference] = 0
                FROM [VaultCountLines] AS [l]
                INNER JOIN [VaultCounts] AS [c] ON [c].[Id] = [l].[VaultCountId]
                WHERE [c].[Status] = 2 AND [l].[CountedQuantity] IS NOT NULL AND [l].[Difference] IS NULL;
                """
            );

            // ── 8. A cari entry's source index leads on the source: a leading TenantId is never sought on ─
            migrationBuilder.DropIndex(
                name: "IX_CurrentAccountEntries_TenantId_SourceKind_SourceId",
                table: "CurrentAccountEntries");

            migrationBuilder.CreateIndex(
                name: "IX_CurrentAccountEntries_SourceKind_SourceId",
                table: "CurrentAccountEntries",
                columns: new[] { "SourceKind", "SourceId" },
                filter: "[SourceId] IS NOT NULL");
        }

        /// <inheritdoc />
        /// <exception cref="NotSupportedException">Always — see the class remarks.</exception>
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException(
                "ReplaceCarryingCostWithTransactionProfit cannot be reverted: the cost bases, positions, coin margins, "
                    + "scrap-silver rows and fiş profit columns it dropped are gone. Restore a backup instead."
            );

        /// <summary>
        /// Runs <paramref name="sql"/> through <c>EXEC</c>, so an idempotent script still compiles when the
        /// batch names a column this migration adds or drops.
        /// </summary>
        private static void Exec(MigrationBuilder migrationBuilder, string sql) =>
            migrationBuilder.Sql($"EXEC(N'{sql.Replace("'", "''", StringComparison.Ordinal)}');");
    }
}
