using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Every table that holds a tenant's rows carries the tenant (spec §8.5): the child tables, reached until now
    /// only through their parent, get <c>TenantId</c>, taken from the parent, and a key to the parent's
    /// <c>(TenantId, Id)</c> in place of the one to its id, so the database refuses a child under another tenant's
    /// parent. A count stops the migration before any column is made NOT NULL if a row found no parent to take its
    /// tenant from.
    /// </summary>
    /// <remarks>
    /// The device's procedures write three of these tables by hand, so they ship with the schema they write: the last
    /// step CREATE OR ALTERs every procedure of <c>Scripts/RFID_SPs.sql</c> and <c>QR_SPs.sql</c>, which name the
    /// tenant on every row they add. In one migration, one transaction: the device API is not behind app_offline, and a
    /// second migration would leave a moment in which the new columns meet the old procedures.
    /// </remarks>
    public partial class TenantOwnedChildTables : Migration
    {
        /// <summary>Each child table, the parent it takes its tenant from, and its column naming the parent.</summary>
        private static readonly (string Child, string Parent, string Key)[] Owners =
        [
            ("CounterpartyTagLinks", "Counterparties", "CounterpartyId"),
            ("InventoryStockDetails", "InventoryStocks", "InventoryStockId"),
            ("InventoryStockParticipants", "InventoryStocks", "InventoryStockId"),
            ("InventoryStockProductSnapshots", "InventoryStocks", "InventoryStockId"),
            ("OrderCatalogProductGroups", "OrderCatalogProducts", "ProductId"),
            ("ProductImages", "Products", "ProductId"),
            ("SaleDocumentItems", "SaleDocuments", "SaleDocumentId"),
            ("SaleDocumentProfits", "SaleDocuments", "SaleDocumentId"),
            ("SaleDocumentTenders", "SaleDocuments", "SaleDocumentId"),
            ("StockPurchaseLines", "StockPurchases", "StockPurchaseId"),
            ("SubscriptionPeriods", "Subscriptions", "SubscriptionId"),
            ("TrackedOrderCalls", "TrackedOrders", "TrackedOrderId"),
            ("TrackedOrderEvents", "TrackedOrders", "TrackedOrderId"),
            ("TransferRequestItems", "TransferRequests", "TransferRequestId"),
            ("VaultUsers", "Vaults", "VaultId"),
        ];

        /// <summary>A link's other parent, which the link is held to by the same tenant.</summary>
        private static readonly (string Child, string Parent, string Key)[] SecondParents =
        [
            ("CounterpartyTagLinks", "CounterpartyTags", "CounterpartyTagId"),
            ("OrderCatalogProductGroups", "OrderProductGroups", "GroupId"),
        ];

        /// <summary>Every row of <paramref name="child"/> takes the tenant of its parent row.</summary>
        internal static string BackfillSql(string child, string parent, string fk) =>
            $"""
                UPDATE c
                SET TenantId = p.TenantId
                FROM {child} c
                JOIN {parent} p ON p.Id = c.{fk}
                """;

        /// <summary>
        /// Every row of <paramref name="child"/> has its parent under its own tenant, or the migration stops here and
        /// no column is made NOT NULL: a row whose parent is gone has no tenant (a NULL matches no parent), and a link
        /// whose other parent is another tenant's would only be refused by that key, with no word of why.
        /// </summary>
        internal static string GuardSql(string child, string parent, string fk) =>
            $"""
                DECLARE @rows int = (
                    SELECT COUNT(*)
                    FROM {child} c
                    WHERE NOT EXISTS (SELECT 1 FROM {parent} p WHERE p.Id = c.{fk} AND p.TenantId = c.TenantId));
                IF @rows > 0
                BEGIN
                    DECLARE @message nvarchar(2048) = CONCAT(
                        N'TenantOwnedChildTables: ', @rows, N' rows of {child} have no {parent} row ',
                        N'under their tenant; no column is made NOT NULL.');
                    THROW 50000, @message, 1;
                END
                """;

        /// <summary>
        /// A data step, wrapped so a script that applies the migration as one batch compiles it after the column
        /// exists — and a procedure, which must start its batch: the idempotent script puts every step inside
        /// <c>IF … BEGIN … END</c>.
        /// </summary>
        private static void Exec(MigrationBuilder migrationBuilder, string sql) =>
            migrationBuilder.Sql($"EXEC(N'{sql.Replace("'", "''")}')");

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. The column, empty, on every child table; each row takes its parent's tenant; the count stops the
            //    migration if a row found none — before any column is made NOT NULL, so nothing is left half done.
            foreach (var (child, _, _) in Owners)
                migrationBuilder.AddColumn<int>(name: "TenantId", table: child, type: "int", nullable: true);

            foreach (var (child, parent, key) in Owners)
                Exec(migrationBuilder, BackfillSql($"[{child}]", $"[{parent}]", key));

            foreach (var (child, parent, key) in Owners.Concat(SecondParents))
                Exec(migrationBuilder, GuardSql($"[{child}]", $"[{parent}]", key));

            foreach (var (child, _, _) in Owners)
                migrationBuilder.AlterColumn<int>(
                    name: "TenantId",
                    table: child,
                    type: "int",
                    nullable: false,
                    oldClrType: typeof(int),
                    oldType: "int",
                    oldNullable: true
                );

            // 2. Each parent's (TenantId, Id), the key its children are held to.
            migrationBuilder.AddUniqueConstraint(
                name: "AK_Vaults_TenantId_Id",
                table: "Vaults",
                columns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_TransferRequests_TenantId_Id",
                table: "TransferRequests",
                columns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Subscriptions_TenantId_Id",
                table: "Subscriptions",
                columns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_StockPurchases_TenantId_Id",
                table: "StockPurchases",
                columns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_SaleDocuments_TenantId_Id",
                table: "SaleDocuments",
                columns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Products_TenantId_Id",
                table: "Products",
                columns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_OrderProductGroups_TenantId_Id",
                table: "OrderProductGroups",
                columns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_OrderCatalogProducts_TenantId_Id",
                table: "OrderCatalogProducts",
                columns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_InventoryStocks_TenantId_Id",
                table: "InventoryStocks",
                columns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_CounterpartyTags_TenantId_Id",
                table: "CounterpartyTags",
                columns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Counterparties_TenantId_Id",
                table: "Counterparties",
                columns: new[] { "TenantId", "Id" }
            );

            // 3. The key to the parent's id alone gives way to the pair, and so do the indexes that led with it: every
            //    read of a child names the tenant now.
            migrationBuilder.DropForeignKey(
                name: "FK_CounterpartyTagLinks_Counterparties_CounterpartyId",
                table: "CounterpartyTagLinks"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_CounterpartyTagLinks_CounterpartyTags_CounterpartyTagId",
                table: "CounterpartyTagLinks"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryStockDetails_InventoryStocks_InventoryStockId",
                table: "InventoryStockDetails"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryStockParticipants_InventoryStocks_InventoryStockId",
                table: "InventoryStockParticipants"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryStockProductSnapshots_InventoryStocks_InventoryStockId",
                table: "InventoryStockProductSnapshots"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_OrderCatalogProductGroups_OrderCatalogProducts_ProductId",
                table: "OrderCatalogProductGroups"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_OrderCatalogProductGroups_OrderProductGroups_GroupId",
                table: "OrderCatalogProductGroups"
            );

            migrationBuilder.DropForeignKey(name: "FK_ProductImages_Products_ProductId", table: "ProductImages");

            migrationBuilder.DropForeignKey(
                name: "FK_SaleDocumentItems_SaleDocuments_SaleDocumentId",
                table: "SaleDocumentItems"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_SaleDocumentProfits_SaleDocuments_SaleDocumentId",
                table: "SaleDocumentProfits"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_SaleDocumentTenders_SaleDocuments_SaleDocumentId",
                table: "SaleDocumentTenders"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_StockPurchaseLines_StockPurchases_StockPurchaseId",
                table: "StockPurchaseLines"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_SubscriptionPeriods_Subscriptions_SubscriptionId",
                table: "SubscriptionPeriods"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_TrackedOrderCalls_TrackedOrders_TrackedOrderId",
                table: "TrackedOrderCalls"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_TrackedOrderEvents_TrackedOrders_TrackedOrderId",
                table: "TrackedOrderEvents"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequestItems_TransferRequests_TransferRequestId",
                table: "TransferRequestItems"
            );

            migrationBuilder.DropForeignKey(name: "FK_VaultUsers_Vaults_VaultId", table: "VaultUsers");

            migrationBuilder.DropIndex(
                name: "IX_TransferRequestItems_TransferRequestId",
                table: "TransferRequestItems"
            );

            migrationBuilder.DropIndex(name: "IX_TrackedOrderEvents_TrackedOrderId", table: "TrackedOrderEvents");

            migrationBuilder.DropIndex(name: "IX_TrackedOrderCalls_TrackedOrderId", table: "TrackedOrderCalls");

            migrationBuilder.DropIndex(name: "IX_StockPurchaseLines_StockPurchaseId", table: "StockPurchaseLines");

            migrationBuilder.DropIndex(
                name: "IX_SaleDocumentTenders_SaleDocumentId_TenderKind",
                table: "SaleDocumentTenders"
            );

            migrationBuilder.DropIndex(name: "IX_SaleDocumentItems_SaleDocumentId", table: "SaleDocumentItems");

            migrationBuilder.DropIndex(
                name: "IX_OrderCatalogProductGroups_GroupId",
                table: "OrderCatalogProductGroups"
            );

            migrationBuilder.CreateIndex(
                name: "IX_VaultUsers_TenantId_VaultId",
                table: "VaultUsers",
                columns: new[] { "TenantId", "VaultId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_TransferRequestItems_TenantId_TransferRequestId",
                table: "TransferRequestItems",
                columns: new[] { "TenantId", "TransferRequestId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderEvents_TenantId_TrackedOrderId",
                table: "TrackedOrderEvents",
                columns: new[] { "TenantId", "TrackedOrderId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderCounters_TenantId",
                table: "TrackedOrderCounters",
                column: "TenantId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderCalls_TenantId_TrackedOrderId",
                table: "TrackedOrderCalls",
                columns: new[] { "TenantId", "TrackedOrderId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionPeriods_TenantId_SubscriptionId",
                table: "SubscriptionPeriods",
                columns: new[] { "TenantId", "SubscriptionId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_StockPurchaseLines_TenantId_StockPurchaseId",
                table: "StockPurchaseLines",
                columns: new[] { "TenantId", "StockPurchaseId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocumentTenders_TenantId_SaleDocumentId_TenderKind",
                table: "SaleDocumentTenders",
                columns: new[] { "TenantId", "SaleDocumentId", "TenderKind" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocumentProfits_TenantId_SaleDocumentId",
                table: "SaleDocumentProfits",
                columns: new[] { "TenantId", "SaleDocumentId" }
            );

            migrationBuilder
                .CreateIndex(
                    name: "IX_SaleDocumentItems_TenantId_SaleDocumentId",
                    table: "SaleDocumentItems",
                    columns: new[] { "TenantId", "SaleDocumentId" }
                )
                .Annotation(
                    "SqlServer:Include",
                    new[]
                    {
                        "ProductId",
                        "Kind",
                        "GoldCoinId",
                        "Purity",
                        "Quantity",
                        "LineTotal",
                        "FineValue",
                        "NetWeight",
                    }
                );

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocumentCounters_TenantId",
                table: "SaleDocumentCounters",
                column: "TenantId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_ProductImages_TenantId_ProductId",
                table: "ProductImages",
                columns: new[] { "TenantId", "ProductId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_ProductCodeCounters_TenantId",
                table: "ProductCodeCounters",
                column: "TenantId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_OrderCatalogProductGroups_TenantId_GroupId",
                table: "OrderCatalogProductGroups",
                columns: new[] { "TenantId", "GroupId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_OrderCatalogProductGroups_TenantId_ProductId",
                table: "OrderCatalogProductGroups",
                columns: new[] { "TenantId", "ProductId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockProductSnapshots_TenantId_InventoryStockId",
                table: "InventoryStockProductSnapshots",
                columns: new[] { "TenantId", "InventoryStockId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockParticipants_TenantId_InventoryStockId",
                table: "InventoryStockParticipants",
                columns: new[] { "TenantId", "InventoryStockId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockDetails_TenantId_InventoryStockId",
                table: "InventoryStockDetails",
                columns: new[] { "TenantId", "InventoryStockId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_CounterpartyTagLinks_TenantId_CounterpartyId",
                table: "CounterpartyTagLinks",
                columns: new[] { "TenantId", "CounterpartyId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_CounterpartyTagLinks_TenantId_CounterpartyTagId",
                table: "CounterpartyTagLinks",
                columns: new[] { "TenantId", "CounterpartyTagId" }
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CounterpartyTagLinks_Counterparties_TenantId_CounterpartyId",
                table: "CounterpartyTagLinks",
                columns: new[] { "TenantId", "CounterpartyId" },
                principalTable: "Counterparties",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CounterpartyTagLinks_CounterpartyTags_TenantId_CounterpartyTagId",
                table: "CounterpartyTagLinks",
                columns: new[] { "TenantId", "CounterpartyTagId" },
                principalTable: "CounterpartyTags",
                principalColumns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryStockDetails_InventoryStocks_TenantId_InventoryStockId",
                table: "InventoryStockDetails",
                columns: new[] { "TenantId", "InventoryStockId" },
                principalTable: "InventoryStocks",
                principalColumns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryStockParticipants_InventoryStocks_TenantId_InventoryStockId",
                table: "InventoryStockParticipants",
                columns: new[] { "TenantId", "InventoryStockId" },
                principalTable: "InventoryStocks",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryStockProductSnapshots_InventoryStocks_TenantId_InventoryStockId",
                table: "InventoryStockProductSnapshots",
                columns: new[] { "TenantId", "InventoryStockId" },
                principalTable: "InventoryStocks",
                principalColumns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddForeignKey(
                name: "FK_OrderCatalogProductGroups_OrderCatalogProducts_TenantId_ProductId",
                table: "OrderCatalogProductGroups",
                columns: new[] { "TenantId", "ProductId" },
                principalTable: "OrderCatalogProducts",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_OrderCatalogProductGroups_OrderProductGroups_TenantId_GroupId",
                table: "OrderCatalogProductGroups",
                columns: new[] { "TenantId", "GroupId" },
                principalTable: "OrderProductGroups",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_ProductImages_Products_TenantId_ProductId",
                table: "ProductImages",
                columns: new[] { "TenantId", "ProductId" },
                principalTable: "Products",
                principalColumns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SaleDocumentItems_SaleDocuments_TenantId_SaleDocumentId",
                table: "SaleDocumentItems",
                columns: new[] { "TenantId", "SaleDocumentId" },
                principalTable: "SaleDocuments",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SaleDocumentProfits_SaleDocuments_TenantId_SaleDocumentId",
                table: "SaleDocumentProfits",
                columns: new[] { "TenantId", "SaleDocumentId" },
                principalTable: "SaleDocuments",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SaleDocumentTenders_SaleDocuments_TenantId_SaleDocumentId",
                table: "SaleDocumentTenders",
                columns: new[] { "TenantId", "SaleDocumentId" },
                principalTable: "SaleDocuments",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_StockPurchaseLines_StockPurchases_TenantId_StockPurchaseId",
                table: "StockPurchaseLines",
                columns: new[] { "TenantId", "StockPurchaseId" },
                principalTable: "StockPurchases",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SubscriptionPeriods_Subscriptions_TenantId_SubscriptionId",
                table: "SubscriptionPeriods",
                columns: new[] { "TenantId", "SubscriptionId" },
                principalTable: "Subscriptions",
                principalColumns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddForeignKey(
                name: "FK_TrackedOrderCalls_TrackedOrders_TenantId_TrackedOrderId",
                table: "TrackedOrderCalls",
                columns: new[] { "TenantId", "TrackedOrderId" },
                principalTable: "TrackedOrders",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_TrackedOrderEvents_TrackedOrders_TenantId_TrackedOrderId",
                table: "TrackedOrderEvents",
                columns: new[] { "TenantId", "TrackedOrderId" },
                principalTable: "TrackedOrders",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequestItems_TransferRequests_TenantId_TransferRequestId",
                table: "TransferRequestItems",
                columns: new[] { "TenantId", "TransferRequestId" },
                principalTable: "TransferRequests",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_VaultUsers_Vaults_TenantId_VaultId",
                table: "VaultUsers",
                columns: new[] { "TenantId", "VaultId" },
                principalTable: "Vaults",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade
            );

            // 4. The procedures, in the same transaction as the columns they write. A procedure keeps the SET options
            //    it was created under, and one created with QUOTED_IDENTIFIER OFF (sqlcmd's default) fails at its
            //    first INSERT into a table with a filtered index (error 1934), so they are set here.
            migrationBuilder.Sql("SET ANSI_NULLS ON; SET QUOTED_IDENTIFIER ON;");
            foreach (var procedure in DeployedProcedures)
                Exec(migrationBuilder, procedure);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The three changed procedures as they were, before the columns they write are gone.
            migrationBuilder.Sql("SET ANSI_NULLS ON; SET QUOTED_IDENTIFIER ON;");
            foreach (var procedure in ProceduresBefore)
                Exec(migrationBuilder, procedure);

            migrationBuilder.DropForeignKey(
                name: "FK_CounterpartyTagLinks_Counterparties_TenantId_CounterpartyId",
                table: "CounterpartyTagLinks"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_CounterpartyTagLinks_CounterpartyTags_TenantId_CounterpartyTagId",
                table: "CounterpartyTagLinks"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryStockDetails_InventoryStocks_TenantId_InventoryStockId",
                table: "InventoryStockDetails"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryStockParticipants_InventoryStocks_TenantId_InventoryStockId",
                table: "InventoryStockParticipants"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryStockProductSnapshots_InventoryStocks_TenantId_InventoryStockId",
                table: "InventoryStockProductSnapshots"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_OrderCatalogProductGroups_OrderCatalogProducts_TenantId_ProductId",
                table: "OrderCatalogProductGroups"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_OrderCatalogProductGroups_OrderProductGroups_TenantId_GroupId",
                table: "OrderCatalogProductGroups"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_ProductImages_Products_TenantId_ProductId",
                table: "ProductImages"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_SaleDocumentItems_SaleDocuments_TenantId_SaleDocumentId",
                table: "SaleDocumentItems"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_SaleDocumentProfits_SaleDocuments_TenantId_SaleDocumentId",
                table: "SaleDocumentProfits"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_SaleDocumentTenders_SaleDocuments_TenantId_SaleDocumentId",
                table: "SaleDocumentTenders"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_StockPurchaseLines_StockPurchases_TenantId_StockPurchaseId",
                table: "StockPurchaseLines"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_SubscriptionPeriods_Subscriptions_TenantId_SubscriptionId",
                table: "SubscriptionPeriods"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_TrackedOrderCalls_TrackedOrders_TenantId_TrackedOrderId",
                table: "TrackedOrderCalls"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_TrackedOrderEvents_TrackedOrders_TenantId_TrackedOrderId",
                table: "TrackedOrderEvents"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequestItems_TransferRequests_TenantId_TransferRequestId",
                table: "TransferRequestItems"
            );

            migrationBuilder.DropForeignKey(name: "FK_VaultUsers_Vaults_TenantId_VaultId", table: "VaultUsers");

            migrationBuilder.DropIndex(name: "IX_VaultUsers_TenantId_VaultId", table: "VaultUsers");

            migrationBuilder.DropUniqueConstraint(name: "AK_Vaults_TenantId_Id", table: "Vaults");

            migrationBuilder.DropUniqueConstraint(name: "AK_TransferRequests_TenantId_Id", table: "TransferRequests");

            migrationBuilder.DropIndex(
                name: "IX_TransferRequestItems_TenantId_TransferRequestId",
                table: "TransferRequestItems"
            );

            migrationBuilder.DropIndex(
                name: "IX_TrackedOrderEvents_TenantId_TrackedOrderId",
                table: "TrackedOrderEvents"
            );

            migrationBuilder.DropIndex(name: "IX_TrackedOrderCounters_TenantId", table: "TrackedOrderCounters");

            migrationBuilder.DropIndex(
                name: "IX_TrackedOrderCalls_TenantId_TrackedOrderId",
                table: "TrackedOrderCalls"
            );

            migrationBuilder.DropUniqueConstraint(name: "AK_Subscriptions_TenantId_Id", table: "Subscriptions");

            migrationBuilder.DropIndex(
                name: "IX_SubscriptionPeriods_TenantId_SubscriptionId",
                table: "SubscriptionPeriods"
            );

            migrationBuilder.DropUniqueConstraint(name: "AK_StockPurchases_TenantId_Id", table: "StockPurchases");

            migrationBuilder.DropIndex(
                name: "IX_StockPurchaseLines_TenantId_StockPurchaseId",
                table: "StockPurchaseLines"
            );

            migrationBuilder.DropIndex(
                name: "IX_SaleDocumentTenders_TenantId_SaleDocumentId_TenderKind",
                table: "SaleDocumentTenders"
            );

            migrationBuilder.DropUniqueConstraint(name: "AK_SaleDocuments_TenantId_Id", table: "SaleDocuments");

            migrationBuilder.DropIndex(
                name: "IX_SaleDocumentProfits_TenantId_SaleDocumentId",
                table: "SaleDocumentProfits"
            );

            migrationBuilder.DropIndex(
                name: "IX_SaleDocumentItems_TenantId_SaleDocumentId",
                table: "SaleDocumentItems"
            );

            migrationBuilder.DropIndex(name: "IX_SaleDocumentCounters_TenantId", table: "SaleDocumentCounters");

            migrationBuilder.DropUniqueConstraint(name: "AK_Products_TenantId_Id", table: "Products");

            migrationBuilder.DropIndex(name: "IX_ProductImages_TenantId_ProductId", table: "ProductImages");

            migrationBuilder.DropIndex(name: "IX_ProductCodeCounters_TenantId", table: "ProductCodeCounters");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_OrderProductGroups_TenantId_Id",
                table: "OrderProductGroups"
            );

            migrationBuilder.DropUniqueConstraint(
                name: "AK_OrderCatalogProducts_TenantId_Id",
                table: "OrderCatalogProducts"
            );

            migrationBuilder.DropIndex(
                name: "IX_OrderCatalogProductGroups_TenantId_GroupId",
                table: "OrderCatalogProductGroups"
            );

            migrationBuilder.DropIndex(
                name: "IX_OrderCatalogProductGroups_TenantId_ProductId",
                table: "OrderCatalogProductGroups"
            );

            migrationBuilder.DropUniqueConstraint(name: "AK_InventoryStocks_TenantId_Id", table: "InventoryStocks");

            migrationBuilder.DropIndex(
                name: "IX_InventoryStockProductSnapshots_TenantId_InventoryStockId",
                table: "InventoryStockProductSnapshots"
            );

            migrationBuilder.DropIndex(
                name: "IX_InventoryStockParticipants_TenantId_InventoryStockId",
                table: "InventoryStockParticipants"
            );

            migrationBuilder.DropIndex(
                name: "IX_InventoryStockDetails_TenantId_InventoryStockId",
                table: "InventoryStockDetails"
            );

            migrationBuilder.DropUniqueConstraint(name: "AK_CounterpartyTags_TenantId_Id", table: "CounterpartyTags");

            migrationBuilder.DropIndex(
                name: "IX_CounterpartyTagLinks_TenantId_CounterpartyId",
                table: "CounterpartyTagLinks"
            );

            migrationBuilder.DropIndex(
                name: "IX_CounterpartyTagLinks_TenantId_CounterpartyTagId",
                table: "CounterpartyTagLinks"
            );

            migrationBuilder.DropUniqueConstraint(name: "AK_Counterparties_TenantId_Id", table: "Counterparties");

            migrationBuilder.DropColumn(name: "TenantId", table: "VaultUsers");

            migrationBuilder.DropColumn(name: "TenantId", table: "TransferRequestItems");

            migrationBuilder.DropColumn(name: "TenantId", table: "TrackedOrderEvents");

            migrationBuilder.DropColumn(name: "TenantId", table: "TrackedOrderCalls");

            migrationBuilder.DropColumn(name: "TenantId", table: "SubscriptionPeriods");

            migrationBuilder.DropColumn(name: "TenantId", table: "StockPurchaseLines");

            migrationBuilder.DropColumn(name: "TenantId", table: "SaleDocumentTenders");

            migrationBuilder.DropColumn(name: "TenantId", table: "SaleDocumentProfits");

            migrationBuilder.DropColumn(name: "TenantId", table: "SaleDocumentItems");

            migrationBuilder.DropColumn(name: "TenantId", table: "ProductImages");

            migrationBuilder.DropColumn(name: "TenantId", table: "OrderCatalogProductGroups");

            migrationBuilder.DropColumn(name: "TenantId", table: "InventoryStockProductSnapshots");

            migrationBuilder.DropColumn(name: "TenantId", table: "InventoryStockParticipants");

            migrationBuilder.DropColumn(name: "TenantId", table: "InventoryStockDetails");

            migrationBuilder.DropColumn(name: "TenantId", table: "CounterpartyTagLinks");

            migrationBuilder.CreateIndex(
                name: "IX_TransferRequestItems_TransferRequestId",
                table: "TransferRequestItems",
                column: "TransferRequestId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderEvents_TrackedOrderId",
                table: "TrackedOrderEvents",
                column: "TrackedOrderId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderCalls_TrackedOrderId",
                table: "TrackedOrderCalls",
                column: "TrackedOrderId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_StockPurchaseLines_StockPurchaseId",
                table: "StockPurchaseLines",
                column: "StockPurchaseId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocumentTenders_SaleDocumentId_TenderKind",
                table: "SaleDocumentTenders",
                columns: new[] { "SaleDocumentId", "TenderKind" }
            );

            migrationBuilder
                .CreateIndex(
                    name: "IX_SaleDocumentItems_SaleDocumentId",
                    table: "SaleDocumentItems",
                    column: "SaleDocumentId"
                )
                .Annotation(
                    "SqlServer:Include",
                    new[]
                    {
                        "ProductId",
                        "Kind",
                        "GoldCoinId",
                        "Purity",
                        "Quantity",
                        "LineTotal",
                        "FineValue",
                        "NetWeight",
                    }
                );

            migrationBuilder.CreateIndex(
                name: "IX_OrderCatalogProductGroups_GroupId",
                table: "OrderCatalogProductGroups",
                column: "GroupId"
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CounterpartyTagLinks_Counterparties_CounterpartyId",
                table: "CounterpartyTagLinks",
                column: "CounterpartyId",
                principalTable: "Counterparties",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CounterpartyTagLinks_CounterpartyTags_CounterpartyTagId",
                table: "CounterpartyTagLinks",
                column: "CounterpartyTagId",
                principalTable: "CounterpartyTags",
                principalColumn: "Id"
            );

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryStockDetails_InventoryStocks_InventoryStockId",
                table: "InventoryStockDetails",
                column: "InventoryStockId",
                principalTable: "InventoryStocks",
                principalColumn: "Id"
            );

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryStockParticipants_InventoryStocks_InventoryStockId",
                table: "InventoryStockParticipants",
                column: "InventoryStockId",
                principalTable: "InventoryStocks",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryStockProductSnapshots_InventoryStocks_InventoryStockId",
                table: "InventoryStockProductSnapshots",
                column: "InventoryStockId",
                principalTable: "InventoryStocks",
                principalColumn: "Id"
            );

            migrationBuilder.AddForeignKey(
                name: "FK_OrderCatalogProductGroups_OrderCatalogProducts_ProductId",
                table: "OrderCatalogProductGroups",
                column: "ProductId",
                principalTable: "OrderCatalogProducts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_OrderCatalogProductGroups_OrderProductGroups_GroupId",
                table: "OrderCatalogProductGroups",
                column: "GroupId",
                principalTable: "OrderProductGroups",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_ProductImages_Products_ProductId",
                table: "ProductImages",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id"
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SaleDocumentItems_SaleDocuments_SaleDocumentId",
                table: "SaleDocumentItems",
                column: "SaleDocumentId",
                principalTable: "SaleDocuments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SaleDocumentProfits_SaleDocuments_SaleDocumentId",
                table: "SaleDocumentProfits",
                column: "SaleDocumentId",
                principalTable: "SaleDocuments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SaleDocumentTenders_SaleDocuments_SaleDocumentId",
                table: "SaleDocumentTenders",
                column: "SaleDocumentId",
                principalTable: "SaleDocuments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_StockPurchaseLines_StockPurchases_StockPurchaseId",
                table: "StockPurchaseLines",
                column: "StockPurchaseId",
                principalTable: "StockPurchases",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SubscriptionPeriods_Subscriptions_SubscriptionId",
                table: "SubscriptionPeriods",
                column: "SubscriptionId",
                principalTable: "Subscriptions",
                principalColumn: "Id"
            );

            migrationBuilder.AddForeignKey(
                name: "FK_TrackedOrderCalls_TrackedOrders_TrackedOrderId",
                table: "TrackedOrderCalls",
                column: "TrackedOrderId",
                principalTable: "TrackedOrders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_TrackedOrderEvents_TrackedOrders_TrackedOrderId",
                table: "TrackedOrderEvents",
                column: "TrackedOrderId",
                principalTable: "TrackedOrders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequestItems_TransferRequests_TransferRequestId",
                table: "TransferRequestItems",
                column: "TransferRequestId",
                principalTable: "TransferRequests",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_VaultUsers_Vaults_VaultId",
                table: "VaultUsers",
                column: "VaultId",
                principalTable: "Vaults",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );
        }
    }
}
