using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Every key between two tenant tables holds the tenant (spec §8.5): the older keys that named a parent by its id
    /// alone become the pair, <c>(TenantId, ParentId)</c> to the parent's <c>(TenantId, Id)</c>, as Task 8 made the
    /// child tables' — so the database refuses a row that points at another tenant's, whatever wrote it. A count stops
    /// the migration before any key is dropped if a row already points at another tenant's parent.
    /// </summary>
    /// <remarks>
    /// No column is added and no row is changed, and the QR close comes to name its tenant in every statement. Each
    /// key keeps its delete action but one: a payment's key to its period set the payment's column null when the
    /// period was deleted, and SQL Server would null the payment's tenant with it (PaymentConfiguration). An index that
    /// led with the parent's id alone gives way to one that leads with the pair, and a <c>TenantId</c> index to the
    /// pair's: every read of these rows names the tenant. The account's one-live-account index keeps its filter on
    /// the pair (CurrentAccountConfiguration).
    /// </remarks>
    public partial class TenantPairKeys : Migration
    {
        /// <summary>
        /// Each key that becomes the pair: the table, the parent it points at, and its column naming the parent.
        /// </summary>
        private static readonly (string Child, string Parent, string Key)[] PairKeys =
        [
            ("AiStudioAssets", "AiStudioJobs", "JobId"),
            ("CardCommissionRates", "Vaults", "VaultId"),
            ("CounterpartyMeasurements", "Counterparties", "CounterpartyId"),
            ("CounterpartyNotes", "Counterparties", "CounterpartyId"),
            ("CounterpartySpecialDates", "Counterparties", "CounterpartyId"),
            ("CreditTransactions", "CreditLots", "LotId"),
            ("CurrentAccountBalances", "CurrentAccounts", "CurrentAccountId"),
            ("CurrentAccountEntries", "CurrentAccounts", "CurrentAccountId"),
            ("CurrentAccountEntries", "IdentityVerifications", "IdentityVerificationId"),
            ("CurrentAccounts", "Counterparties", "CounterpartyId"),
            ("FreezeListMatches", "Counterparties", "CounterpartyId"),
            ("FreezeListScreenings", "Counterparties", "CounterpartyId"),
            ("IdentityVerifications", "Counterparties", "CounterpartyId"),
            ("InventoryStockDetails", "Products", "ProductId"),
            ("InventoryStocks", "Stores", "StoreId"),
            ("Invoices", "SaleDocuments", "SaleDocumentId"),
            ("OrderCatalogProducts", "OrderProductKinds", "KindId"),
            ("OrderProductGroups", "OrderProductKinds", "KindId"),
            ("Payments", "SubscriptionPeriods", "SubscriptionPeriodId"),
            ("PriceScreens", "Stores", "StoreId"),
            ("Products", "Stores", "StoreId"),
            ("SaleDocumentItems", "Products", "ProductId"),
            ("SaleDocuments", "Counterparties", "CounterpartyId"),
            ("SaleDocuments", "IdentityVerifications", "IdentityVerificationId"),
            ("SaleDocuments", "Stores", "StoreId"),
            ("SaleDocuments", "Vaults", "VaultId"),
            ("SaleDocumentTenders", "Vaults", "SettlementVaultId"),
            ("StockPurchases", "Counterparties", "CounterpartyId"),
            ("StockPurchases", "Stores", "StoreId"),
            ("StockPurchases", "Vaults", "VaultId"),
            ("TrackedOrderLines", "OrderCatalogProducts", "CatalogProductId"),
            ("TrackedOrderLines", "ProductionStages", "ProductionStageId"),
            ("TrackedOrders", "TrackedOrders", "SourceOrderId"),
            ("TrackedOrders", "WhatsAppCustomers", "CustomerId"),
            ("TransferRequestItems", "Products", "ProductId"),
            ("TransferRequests", "Stores", "SourceStoreId"),
            ("TransferRequests", "Stores", "TargetStoreId"),
            ("VaultBalances", "Vaults", "VaultId"),
            ("VaultCountLines", "VaultCounts", "VaultCountId"),
            ("VaultCounts", "Vaults", "VaultId"),
            ("VaultMovements", "Vaults", "VaultId"),
            ("Vaults", "Stores", "StoreId"),
            ("VaultTransactions", "Vaults", "VaultId"),
            ("VaultTransferItems", "VaultTransfers", "VaultTransferId"),
            ("VaultTransfers", "Vaults", "SourceVaultId"),
            ("VaultTransfers", "Vaults", "TargetVaultId"),
        ];

        /// <summary>
        /// Every row of <paramref name="child"/> that names a parent names one under its own tenant, or the migration
        /// stops here, before any key is dropped: the pair would refuse that row with no word of which or why.
        /// </summary>
        internal static string GuardSql(string child, string parent, string fk) =>
            $"""
                DECLARE @rows int = (
                    SELECT COUNT(*)
                    FROM {child} c
                    WHERE c.{fk} IS NOT NULL
                      AND NOT EXISTS (SELECT 1 FROM {parent} p WHERE p.Id = c.{fk} AND p.TenantId = c.TenantId));
                IF @rows > 0
                BEGIN
                    DECLARE @message nvarchar(2048) = CONCAT(
                        N'TenantPairKeys: ', @rows, N' rows of {child} point at a {parent} row of another tenant ',
                        N'by {fk}; no key is changed.');
                    THROW 50000, @message, 1;
                END
                """;

        /// <summary>
        /// A step wrapped in <c>EXEC</c>, as Task 8's are: the idempotent script puts every step inside
        /// <c>IF … BEGIN … END</c>, and a procedure must start its batch.
        /// </summary>
        private static void Exec(MigrationBuilder migrationBuilder, string sql) =>
            migrationBuilder.Sql($"EXEC(N'{sql.Replace("'", "''")}')");

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Every row already points at its own tenant's parent, or nothing changes.
            foreach (var (child, parent, key) in PairKeys)
                Exec(migrationBuilder, GuardSql($"[{child}]", $"[{parent}]", key));

            // 2. The keys to the parent's id alone, and the indexes that led with it or with TenantId alone, give way.
            migrationBuilder.DropForeignKey(name: "FK_AiStudioAssets_AiStudioJobs_JobId", table: "AiStudioAssets");

            migrationBuilder.DropForeignKey(
                name: "FK_CardCommissionRates_Vaults_VaultId",
                table: "CardCommissionRates"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_CounterpartyMeasurements_Counterparties_CounterpartyId",
                table: "CounterpartyMeasurements"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_CounterpartyNotes_Counterparties_CounterpartyId",
                table: "CounterpartyNotes"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_CounterpartySpecialDates_Counterparties_CounterpartyId",
                table: "CounterpartySpecialDates"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_CreditTransactions_CreditLots_LotId",
                table: "CreditTransactions"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_CurrentAccountBalances_CurrentAccounts_CurrentAccountId",
                table: "CurrentAccountBalances"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_CurrentAccountEntries_CurrentAccounts_CurrentAccountId",
                table: "CurrentAccountEntries"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_CurrentAccountEntries_IdentityVerifications_IdentityVerificationId",
                table: "CurrentAccountEntries"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_CurrentAccounts_Counterparties_CounterpartyId",
                table: "CurrentAccounts"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_FreezeListMatches_Counterparties_CounterpartyId",
                table: "FreezeListMatches"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_FreezeListScreenings_Counterparties_CounterpartyId",
                table: "FreezeListScreenings"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_IdentityVerifications_Counterparties_CounterpartyId",
                table: "IdentityVerifications"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryStockDetails_Products_ProductId",
                table: "InventoryStockDetails"
            );

            migrationBuilder.DropForeignKey(name: "FK_InventoryStocks_Stores_StoreId", table: "InventoryStocks");

            migrationBuilder.DropForeignKey(name: "FK_Invoices_SaleDocuments_SaleDocumentId", table: "Invoices");

            migrationBuilder.DropForeignKey(
                name: "FK_OrderCatalogProducts_OrderProductKinds_KindId",
                table: "OrderCatalogProducts"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_OrderProductGroups_OrderProductKinds_KindId",
                table: "OrderProductGroups"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_Payments_SubscriptionPeriods_SubscriptionPeriodId",
                table: "Payments"
            );

            migrationBuilder.DropForeignKey(name: "FK_PriceScreens_Stores_StoreId", table: "PriceScreens");

            migrationBuilder.DropForeignKey(name: "FK_Products_Stores_StoreId", table: "Products");

            migrationBuilder.DropForeignKey(
                name: "FK_SaleDocumentItems_Products_ProductId",
                table: "SaleDocumentItems"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_SaleDocuments_Counterparties_CounterpartyId",
                table: "SaleDocuments"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_SaleDocuments_IdentityVerifications_IdentityVerificationId",
                table: "SaleDocuments"
            );

            migrationBuilder.DropForeignKey(name: "FK_SaleDocuments_Stores_StoreId", table: "SaleDocuments");

            migrationBuilder.DropForeignKey(name: "FK_SaleDocuments_Vaults_VaultId", table: "SaleDocuments");

            migrationBuilder.DropForeignKey(
                name: "FK_SaleDocumentTenders_Vaults_SettlementVaultId",
                table: "SaleDocumentTenders"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_StockPurchases_Counterparties_CounterpartyId",
                table: "StockPurchases"
            );

            migrationBuilder.DropForeignKey(name: "FK_StockPurchases_Stores_StoreId", table: "StockPurchases");

            migrationBuilder.DropForeignKey(name: "FK_StockPurchases_Vaults_VaultId", table: "StockPurchases");

            migrationBuilder.DropForeignKey(
                name: "FK_TrackedOrderLines_OrderCatalogProducts_CatalogProductId",
                table: "TrackedOrderLines"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_TrackedOrderLines_ProductionStages_ProductionStageId",
                table: "TrackedOrderLines"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_TrackedOrders_TrackedOrders_SourceOrderId",
                table: "TrackedOrders"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_TrackedOrders_WhatsAppCustomers_CustomerId",
                table: "TrackedOrders"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequestItems_Products_ProductId",
                table: "TransferRequestItems"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequests_Stores_SourceStoreId",
                table: "TransferRequests"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequests_Stores_TargetStoreId",
                table: "TransferRequests"
            );

            migrationBuilder.DropForeignKey(name: "FK_VaultBalances_Vaults_VaultId", table: "VaultBalances");

            migrationBuilder.DropForeignKey(
                name: "FK_VaultCountLines_VaultCounts_VaultCountId",
                table: "VaultCountLines"
            );

            migrationBuilder.DropForeignKey(name: "FK_VaultCounts_Vaults_VaultId", table: "VaultCounts");

            migrationBuilder.DropForeignKey(name: "FK_VaultMovements_Vaults_VaultId", table: "VaultMovements");

            migrationBuilder.DropForeignKey(name: "FK_Vaults_Stores_StoreId", table: "Vaults");

            migrationBuilder.DropForeignKey(name: "FK_VaultTransactions_Vaults_VaultId", table: "VaultTransactions");

            migrationBuilder.DropForeignKey(
                name: "FK_VaultTransferItems_VaultTransfers_VaultTransferId",
                table: "VaultTransferItems"
            );

            migrationBuilder.DropForeignKey(name: "FK_VaultTransfers_Vaults_SourceVaultId", table: "VaultTransfers");

            migrationBuilder.DropForeignKey(name: "FK_VaultTransfers_Vaults_TargetVaultId", table: "VaultTransfers");

            migrationBuilder.DropIndex(name: "IX_VaultTransfers_TenantId", table: "VaultTransfers");

            migrationBuilder.DropIndex(name: "IX_VaultTransferItems_TenantId", table: "VaultTransferItems");

            migrationBuilder.DropIndex(name: "IX_VaultTransactions_TenantId", table: "VaultTransactions");

            migrationBuilder.DropIndex(name: "IX_Vaults_StoreId", table: "Vaults");

            migrationBuilder.DropIndex(name: "IX_VaultMovements_TenantId", table: "VaultMovements");

            migrationBuilder.DropIndex(name: "IX_VaultCounts_TenantId", table: "VaultCounts");

            migrationBuilder.DropIndex(name: "IX_VaultCountLines_TenantId", table: "VaultCountLines");

            migrationBuilder.DropIndex(name: "IX_VaultBalances_TenantId", table: "VaultBalances");

            migrationBuilder.DropIndex(name: "IX_TransferRequests_SourceStoreId", table: "TransferRequests");

            migrationBuilder.DropIndex(name: "IX_TransferRequests_TargetStoreId", table: "TransferRequests");

            migrationBuilder.DropIndex(name: "IX_TransferRequestItems_ProductId", table: "TransferRequestItems");

            migrationBuilder.DropIndex(name: "IX_TrackedOrders_CustomerId", table: "TrackedOrders");

            migrationBuilder.DropIndex(name: "IX_TrackedOrderLines_CatalogProductId", table: "TrackedOrderLines");

            migrationBuilder.DropIndex(name: "IX_TrackedOrderLines_ProductionStageId", table: "TrackedOrderLines");

            migrationBuilder.DropIndex(name: "IX_StockPurchases_CounterpartyId", table: "StockPurchases");

            migrationBuilder.DropIndex(name: "IX_StockPurchases_StoreId", table: "StockPurchases");

            migrationBuilder.DropIndex(name: "IX_StockPurchases_VaultId", table: "StockPurchases");

            migrationBuilder.DropIndex(name: "IX_SaleDocumentTenders_SettlementVaultId", table: "SaleDocumentTenders");

            migrationBuilder.DropIndex(name: "IX_SaleDocuments_CounterpartyId", table: "SaleDocuments");

            migrationBuilder.DropIndex(name: "IX_SaleDocuments_IdentityVerificationId", table: "SaleDocuments");

            migrationBuilder.DropIndex(name: "IX_SaleDocuments_StoreId", table: "SaleDocuments");

            migrationBuilder.DropIndex(name: "IX_Products_StoreId", table: "Products");

            migrationBuilder.DropIndex(name: "IX_PriceScreens_StoreId", table: "PriceScreens");

            migrationBuilder.DropIndex(name: "IX_Payments_SubscriptionPeriodId", table: "Payments");

            migrationBuilder.DropIndex(name: "IX_OrderProductGroups_KindId", table: "OrderProductGroups");

            migrationBuilder.DropIndex(name: "IX_OrderCatalogProducts_KindId", table: "OrderCatalogProducts");

            migrationBuilder.DropIndex(name: "IX_Invoices_SaleDocumentId", table: "Invoices");

            migrationBuilder.DropIndex(name: "IX_InventoryStocks_StoreId", table: "InventoryStocks");

            migrationBuilder.DropIndex(name: "IX_InventoryStockDetails_ProductId", table: "InventoryStockDetails");

            migrationBuilder.DropIndex(name: "IX_IdentityVerifications_CounterpartyId", table: "IdentityVerifications");

            migrationBuilder.DropIndex(name: "IX_FreezeListScreenings_CounterpartyId", table: "FreezeListScreenings");

            migrationBuilder.DropIndex(name: "IX_FreezeListMatches_CounterpartyId", table: "FreezeListMatches");

            migrationBuilder.DropIndex(name: "IX_CurrentAccounts_CounterpartyId", table: "CurrentAccounts");

            migrationBuilder.DropIndex(name: "IX_CurrentAccounts_TenantId", table: "CurrentAccounts");

            migrationBuilder.DropIndex(
                name: "IX_CurrentAccountEntries_IdentityVerificationId",
                table: "CurrentAccountEntries"
            );

            migrationBuilder.DropIndex(name: "IX_CurrentAccountEntries_TenantId", table: "CurrentAccountEntries");

            migrationBuilder.DropIndex(name: "IX_CurrentAccountBalances_TenantId", table: "CurrentAccountBalances");

            migrationBuilder.DropIndex(name: "IX_CreditTransactions_LotId", table: "CreditTransactions");

            migrationBuilder.DropIndex(name: "IX_CounterpartyNotes_TenantId", table: "CounterpartyNotes");

            migrationBuilder.DropIndex(name: "IX_CounterpartyMeasurements_TenantId", table: "CounterpartyMeasurements");

            migrationBuilder.DropIndex(name: "IX_CardCommissionRates_VaultId", table: "CardCommissionRates");

            migrationBuilder.DropIndex(name: "IX_AiStudioJobs_TenantId", table: "AiStudioJobs");

            migrationBuilder.DropIndex(name: "IX_AiStudioAssets_JobId", table: "AiStudioAssets");

            // 3. Each parent's (TenantId, Id), the indexes that lead with the pair, and the pairs, created WITH CHECK.
            migrationBuilder.AddUniqueConstraint(
                name: "AK_WhatsAppCustomers_TenantId_Id",
                table: "WhatsAppCustomers",
                columns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_VaultTransfers_TenantId_Id",
                table: "VaultTransfers",
                columns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_VaultCounts_TenantId_Id",
                table: "VaultCounts",
                columns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_SubscriptionPeriods_TenantId_Id",
                table: "SubscriptionPeriods",
                columns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Stores_TenantId_Id",
                table: "Stores",
                columns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_ProductionStages_TenantId_Id",
                table: "ProductionStages",
                columns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_OrderProductKinds_TenantId_Id",
                table: "OrderProductKinds",
                columns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_IdentityVerifications_TenantId_Id",
                table: "IdentityVerifications",
                columns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_CurrentAccounts_TenantId_Id",
                table: "CurrentAccounts",
                columns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_CreditLots_TenantId_Id",
                table: "CreditLots",
                columns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_AiStudioJobs_TenantId_Id",
                table: "AiStudioJobs",
                columns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_VaultTransfers_TenantId_SourceVaultId",
                table: "VaultTransfers",
                columns: new[] { "TenantId", "SourceVaultId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_VaultTransfers_TenantId_TargetVaultId",
                table: "VaultTransfers",
                columns: new[] { "TenantId", "TargetVaultId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_VaultTransferItems_TenantId_VaultTransferId",
                table: "VaultTransferItems",
                columns: new[] { "TenantId", "VaultTransferId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_VaultTransactions_TenantId_VaultId",
                table: "VaultTransactions",
                columns: new[] { "TenantId", "VaultId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_VaultMovements_TenantId_VaultId",
                table: "VaultMovements",
                columns: new[] { "TenantId", "VaultId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_VaultCounts_TenantId_VaultId",
                table: "VaultCounts",
                columns: new[] { "TenantId", "VaultId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_VaultCountLines_TenantId_VaultCountId",
                table: "VaultCountLines",
                columns: new[] { "TenantId", "VaultCountId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_VaultBalances_TenantId_VaultId",
                table: "VaultBalances",
                columns: new[] { "TenantId", "VaultId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_TransferRequestItems_TenantId_ProductId",
                table: "TransferRequestItems",
                columns: new[] { "TenantId", "ProductId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrders_TenantId_CustomerId",
                table: "TrackedOrders",
                columns: new[] { "TenantId", "CustomerId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderLines_TenantId_CatalogProductId",
                table: "TrackedOrderLines",
                columns: new[] { "TenantId", "CatalogProductId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderLines_TenantId_ProductionStageId",
                table: "TrackedOrderLines",
                columns: new[] { "TenantId", "ProductionStageId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_StockPurchases_TenantId_StoreId",
                table: "StockPurchases",
                columns: new[] { "TenantId", "StoreId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_StockPurchases_TenantId_VaultId",
                table: "StockPurchases",
                columns: new[] { "TenantId", "VaultId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocumentTenders_TenantId_SettlementVaultId",
                table: "SaleDocumentTenders",
                columns: new[] { "TenantId", "SettlementVaultId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocuments_TenantId_IdentityVerificationId",
                table: "SaleDocuments",
                columns: new[] { "TenantId", "IdentityVerificationId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocuments_TenantId_StoreId",
                table: "SaleDocuments",
                columns: new[] { "TenantId", "StoreId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocuments_TenantId_VaultId",
                table: "SaleDocuments",
                columns: new[] { "TenantId", "VaultId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocumentItems_TenantId_ProductId",
                table: "SaleDocumentItems",
                columns: new[] { "TenantId", "ProductId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_Payments_TenantId_SubscriptionPeriodId",
                table: "Payments",
                columns: new[] { "TenantId", "SubscriptionPeriodId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_OrderCatalogProducts_TenantId_KindId",
                table: "OrderCatalogProducts",
                columns: new[] { "TenantId", "KindId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockDetails_TenantId_ProductId",
                table: "InventoryStockDetails",
                columns: new[] { "TenantId", "ProductId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_CurrentAccounts_TenantId_CounterpartyId",
                table: "CurrentAccounts",
                columns: new[] { "TenantId", "CounterpartyId" },
                unique: true,
                filter: "[IsDeleted] = 0"
            );

            migrationBuilder.CreateIndex(
                name: "IX_CurrentAccountEntries_TenantId_CurrentAccountId",
                table: "CurrentAccountEntries",
                columns: new[] { "TenantId", "CurrentAccountId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_CurrentAccountEntries_TenantId_IdentityVerificationId",
                table: "CurrentAccountEntries",
                columns: new[] { "TenantId", "IdentityVerificationId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_CurrentAccountBalances_TenantId_CurrentAccountId",
                table: "CurrentAccountBalances",
                columns: new[] { "TenantId", "CurrentAccountId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_CreditTransactions_TenantId_LotId",
                table: "CreditTransactions",
                columns: new[] { "TenantId", "LotId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_CounterpartySpecialDates_TenantId_CounterpartyId",
                table: "CounterpartySpecialDates",
                columns: new[] { "TenantId", "CounterpartyId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_CounterpartyNotes_TenantId_CounterpartyId",
                table: "CounterpartyNotes",
                columns: new[] { "TenantId", "CounterpartyId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_CounterpartyMeasurements_TenantId_CounterpartyId",
                table: "CounterpartyMeasurements",
                columns: new[] { "TenantId", "CounterpartyId" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioAssets_TenantId_JobId",
                table: "AiStudioAssets",
                columns: new[] { "TenantId", "JobId" }
            );

            migrationBuilder.AddForeignKey(
                name: "FK_AiStudioAssets_AiStudioJobs_TenantId_JobId",
                table: "AiStudioAssets",
                columns: new[] { "TenantId", "JobId" },
                principalTable: "AiStudioJobs",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CardCommissionRates_Vaults_TenantId_VaultId",
                table: "CardCommissionRates",
                columns: new[] { "TenantId", "VaultId" },
                principalTable: "Vaults",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CounterpartyMeasurements_Counterparties_TenantId_CounterpartyId",
                table: "CounterpartyMeasurements",
                columns: new[] { "TenantId", "CounterpartyId" },
                principalTable: "Counterparties",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CounterpartyNotes_Counterparties_TenantId_CounterpartyId",
                table: "CounterpartyNotes",
                columns: new[] { "TenantId", "CounterpartyId" },
                principalTable: "Counterparties",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CounterpartySpecialDates_Counterparties_TenantId_CounterpartyId",
                table: "CounterpartySpecialDates",
                columns: new[] { "TenantId", "CounterpartyId" },
                principalTable: "Counterparties",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CreditTransactions_CreditLots_TenantId_LotId",
                table: "CreditTransactions",
                columns: new[] { "TenantId", "LotId" },
                principalTable: "CreditLots",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CurrentAccountBalances_CurrentAccounts_TenantId_CurrentAccountId",
                table: "CurrentAccountBalances",
                columns: new[] { "TenantId", "CurrentAccountId" },
                principalTable: "CurrentAccounts",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CurrentAccountEntries_CurrentAccounts_TenantId_CurrentAccountId",
                table: "CurrentAccountEntries",
                columns: new[] { "TenantId", "CurrentAccountId" },
                principalTable: "CurrentAccounts",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CurrentAccountEntries_IdentityVerifications_TenantId_IdentityVerificationId",
                table: "CurrentAccountEntries",
                columns: new[] { "TenantId", "IdentityVerificationId" },
                principalTable: "IdentityVerifications",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CurrentAccounts_Counterparties_TenantId_CounterpartyId",
                table: "CurrentAccounts",
                columns: new[] { "TenantId", "CounterpartyId" },
                principalTable: "Counterparties",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_FreezeListMatches_Counterparties_TenantId_CounterpartyId",
                table: "FreezeListMatches",
                columns: new[] { "TenantId", "CounterpartyId" },
                principalTable: "Counterparties",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_FreezeListScreenings_Counterparties_TenantId_CounterpartyId",
                table: "FreezeListScreenings",
                columns: new[] { "TenantId", "CounterpartyId" },
                principalTable: "Counterparties",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_IdentityVerifications_Counterparties_TenantId_CounterpartyId",
                table: "IdentityVerifications",
                columns: new[] { "TenantId", "CounterpartyId" },
                principalTable: "Counterparties",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryStockDetails_Products_TenantId_ProductId",
                table: "InventoryStockDetails",
                columns: new[] { "TenantId", "ProductId" },
                principalTable: "Products",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryStocks_Stores_TenantId_StoreId",
                table: "InventoryStocks",
                columns: new[] { "TenantId", "StoreId" },
                principalTable: "Stores",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_Invoices_SaleDocuments_TenantId_SaleDocumentId",
                table: "Invoices",
                columns: new[] { "TenantId", "SaleDocumentId" },
                principalTable: "SaleDocuments",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_OrderCatalogProducts_OrderProductKinds_TenantId_KindId",
                table: "OrderCatalogProducts",
                columns: new[] { "TenantId", "KindId" },
                principalTable: "OrderProductKinds",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_OrderProductGroups_OrderProductKinds_TenantId_KindId",
                table: "OrderProductGroups",
                columns: new[] { "TenantId", "KindId" },
                principalTable: "OrderProductKinds",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_Payments_SubscriptionPeriods_TenantId_SubscriptionPeriodId",
                table: "Payments",
                columns: new[] { "TenantId", "SubscriptionPeriodId" },
                principalTable: "SubscriptionPeriods",
                principalColumns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddForeignKey(
                name: "FK_PriceScreens_Stores_TenantId_StoreId",
                table: "PriceScreens",
                columns: new[] { "TenantId", "StoreId" },
                principalTable: "Stores",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_Products_Stores_TenantId_StoreId",
                table: "Products",
                columns: new[] { "TenantId", "StoreId" },
                principalTable: "Stores",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SaleDocumentItems_Products_TenantId_ProductId",
                table: "SaleDocumentItems",
                columns: new[] { "TenantId", "ProductId" },
                principalTable: "Products",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SaleDocuments_Counterparties_TenantId_CounterpartyId",
                table: "SaleDocuments",
                columns: new[] { "TenantId", "CounterpartyId" },
                principalTable: "Counterparties",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SaleDocuments_IdentityVerifications_TenantId_IdentityVerificationId",
                table: "SaleDocuments",
                columns: new[] { "TenantId", "IdentityVerificationId" },
                principalTable: "IdentityVerifications",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SaleDocuments_Stores_TenantId_StoreId",
                table: "SaleDocuments",
                columns: new[] { "TenantId", "StoreId" },
                principalTable: "Stores",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SaleDocuments_Vaults_TenantId_VaultId",
                table: "SaleDocuments",
                columns: new[] { "TenantId", "VaultId" },
                principalTable: "Vaults",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SaleDocumentTenders_Vaults_TenantId_SettlementVaultId",
                table: "SaleDocumentTenders",
                columns: new[] { "TenantId", "SettlementVaultId" },
                principalTable: "Vaults",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_StockPurchases_Counterparties_TenantId_CounterpartyId",
                table: "StockPurchases",
                columns: new[] { "TenantId", "CounterpartyId" },
                principalTable: "Counterparties",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_StockPurchases_Stores_TenantId_StoreId",
                table: "StockPurchases",
                columns: new[] { "TenantId", "StoreId" },
                principalTable: "Stores",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_StockPurchases_Vaults_TenantId_VaultId",
                table: "StockPurchases",
                columns: new[] { "TenantId", "VaultId" },
                principalTable: "Vaults",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_TrackedOrderLines_OrderCatalogProducts_TenantId_CatalogProductId",
                table: "TrackedOrderLines",
                columns: new[] { "TenantId", "CatalogProductId" },
                principalTable: "OrderCatalogProducts",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_TrackedOrderLines_ProductionStages_TenantId_ProductionStageId",
                table: "TrackedOrderLines",
                columns: new[] { "TenantId", "ProductionStageId" },
                principalTable: "ProductionStages",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_TrackedOrders_TrackedOrders_TenantId_SourceOrderId",
                table: "TrackedOrders",
                columns: new[] { "TenantId", "SourceOrderId" },
                principalTable: "TrackedOrders",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_TrackedOrders_WhatsAppCustomers_TenantId_CustomerId",
                table: "TrackedOrders",
                columns: new[] { "TenantId", "CustomerId" },
                principalTable: "WhatsAppCustomers",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequestItems_Products_TenantId_ProductId",
                table: "TransferRequestItems",
                columns: new[] { "TenantId", "ProductId" },
                principalTable: "Products",
                principalColumns: new[] { "TenantId", "Id" }
            );

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequests_Stores_TenantId_SourceStoreId",
                table: "TransferRequests",
                columns: new[] { "TenantId", "SourceStoreId" },
                principalTable: "Stores",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequests_Stores_TenantId_TargetStoreId",
                table: "TransferRequests",
                columns: new[] { "TenantId", "TargetStoreId" },
                principalTable: "Stores",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_VaultBalances_Vaults_TenantId_VaultId",
                table: "VaultBalances",
                columns: new[] { "TenantId", "VaultId" },
                principalTable: "Vaults",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_VaultCountLines_VaultCounts_TenantId_VaultCountId",
                table: "VaultCountLines",
                columns: new[] { "TenantId", "VaultCountId" },
                principalTable: "VaultCounts",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_VaultCounts_Vaults_TenantId_VaultId",
                table: "VaultCounts",
                columns: new[] { "TenantId", "VaultId" },
                principalTable: "Vaults",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_VaultMovements_Vaults_TenantId_VaultId",
                table: "VaultMovements",
                columns: new[] { "TenantId", "VaultId" },
                principalTable: "Vaults",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_Vaults_Stores_TenantId_StoreId",
                table: "Vaults",
                columns: new[] { "TenantId", "StoreId" },
                principalTable: "Stores",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_VaultTransactions_Vaults_TenantId_VaultId",
                table: "VaultTransactions",
                columns: new[] { "TenantId", "VaultId" },
                principalTable: "Vaults",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_VaultTransferItems_VaultTransfers_TenantId_VaultTransferId",
                table: "VaultTransferItems",
                columns: new[] { "TenantId", "VaultTransferId" },
                principalTable: "VaultTransfers",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_VaultTransfers_Vaults_TenantId_SourceVaultId",
                table: "VaultTransfers",
                columns: new[] { "TenantId", "SourceVaultId" },
                principalTable: "Vaults",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_VaultTransfers_Vaults_TenantId_TargetVaultId",
                table: "VaultTransfers",
                columns: new[] { "TenantId", "TargetVaultId" },
                principalTable: "Vaults",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict
            );

            // 4. The QR close names its tenant in every statement (Procedures.cs). A procedure keeps the SET options it
            //    was created under, and one without QUOTED_IDENTIFIER fails at its first INSERT into a table with a
            //    filtered index (error 1934), so they are set here.
            migrationBuilder.Sql("SET ANSI_NULLS ON; SET QUOTED_IDENTIFIER ON;");
            Exec(migrationBuilder, QrFinalizeInventoryStock);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The QR close as it was.
            migrationBuilder.Sql("SET ANSI_NULLS ON; SET QUOTED_IDENTIFIER ON;");
            Exec(migrationBuilder, QrFinalizeInventoryStockBefore);

            migrationBuilder.DropForeignKey(
                name: "FK_AiStudioAssets_AiStudioJobs_TenantId_JobId",
                table: "AiStudioAssets"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_CardCommissionRates_Vaults_TenantId_VaultId",
                table: "CardCommissionRates"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_CounterpartyMeasurements_Counterparties_TenantId_CounterpartyId",
                table: "CounterpartyMeasurements"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_CounterpartyNotes_Counterparties_TenantId_CounterpartyId",
                table: "CounterpartyNotes"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_CounterpartySpecialDates_Counterparties_TenantId_CounterpartyId",
                table: "CounterpartySpecialDates"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_CreditTransactions_CreditLots_TenantId_LotId",
                table: "CreditTransactions"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_CurrentAccountBalances_CurrentAccounts_TenantId_CurrentAccountId",
                table: "CurrentAccountBalances"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_CurrentAccountEntries_CurrentAccounts_TenantId_CurrentAccountId",
                table: "CurrentAccountEntries"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_CurrentAccountEntries_IdentityVerifications_TenantId_IdentityVerificationId",
                table: "CurrentAccountEntries"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_CurrentAccounts_Counterparties_TenantId_CounterpartyId",
                table: "CurrentAccounts"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_FreezeListMatches_Counterparties_TenantId_CounterpartyId",
                table: "FreezeListMatches"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_FreezeListScreenings_Counterparties_TenantId_CounterpartyId",
                table: "FreezeListScreenings"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_IdentityVerifications_Counterparties_TenantId_CounterpartyId",
                table: "IdentityVerifications"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryStockDetails_Products_TenantId_ProductId",
                table: "InventoryStockDetails"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryStocks_Stores_TenantId_StoreId",
                table: "InventoryStocks"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_Invoices_SaleDocuments_TenantId_SaleDocumentId",
                table: "Invoices"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_OrderCatalogProducts_OrderProductKinds_TenantId_KindId",
                table: "OrderCatalogProducts"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_OrderProductGroups_OrderProductKinds_TenantId_KindId",
                table: "OrderProductGroups"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_Payments_SubscriptionPeriods_TenantId_SubscriptionPeriodId",
                table: "Payments"
            );

            migrationBuilder.DropForeignKey(name: "FK_PriceScreens_Stores_TenantId_StoreId", table: "PriceScreens");

            migrationBuilder.DropForeignKey(name: "FK_Products_Stores_TenantId_StoreId", table: "Products");

            migrationBuilder.DropForeignKey(
                name: "FK_SaleDocumentItems_Products_TenantId_ProductId",
                table: "SaleDocumentItems"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_SaleDocuments_Counterparties_TenantId_CounterpartyId",
                table: "SaleDocuments"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_SaleDocuments_IdentityVerifications_TenantId_IdentityVerificationId",
                table: "SaleDocuments"
            );

            migrationBuilder.DropForeignKey(name: "FK_SaleDocuments_Stores_TenantId_StoreId", table: "SaleDocuments");

            migrationBuilder.DropForeignKey(name: "FK_SaleDocuments_Vaults_TenantId_VaultId", table: "SaleDocuments");

            migrationBuilder.DropForeignKey(
                name: "FK_SaleDocumentTenders_Vaults_TenantId_SettlementVaultId",
                table: "SaleDocumentTenders"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_StockPurchases_Counterparties_TenantId_CounterpartyId",
                table: "StockPurchases"
            );

            migrationBuilder.DropForeignKey(name: "FK_StockPurchases_Stores_TenantId_StoreId", table: "StockPurchases");

            migrationBuilder.DropForeignKey(name: "FK_StockPurchases_Vaults_TenantId_VaultId", table: "StockPurchases");

            migrationBuilder.DropForeignKey(
                name: "FK_TrackedOrderLines_OrderCatalogProducts_TenantId_CatalogProductId",
                table: "TrackedOrderLines"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_TrackedOrderLines_ProductionStages_TenantId_ProductionStageId",
                table: "TrackedOrderLines"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_TrackedOrders_TrackedOrders_TenantId_SourceOrderId",
                table: "TrackedOrders"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_TrackedOrders_WhatsAppCustomers_TenantId_CustomerId",
                table: "TrackedOrders"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequestItems_Products_TenantId_ProductId",
                table: "TransferRequestItems"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequests_Stores_TenantId_SourceStoreId",
                table: "TransferRequests"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequests_Stores_TenantId_TargetStoreId",
                table: "TransferRequests"
            );

            migrationBuilder.DropForeignKey(name: "FK_VaultBalances_Vaults_TenantId_VaultId", table: "VaultBalances");

            migrationBuilder.DropForeignKey(
                name: "FK_VaultCountLines_VaultCounts_TenantId_VaultCountId",
                table: "VaultCountLines"
            );

            migrationBuilder.DropForeignKey(name: "FK_VaultCounts_Vaults_TenantId_VaultId", table: "VaultCounts");

            migrationBuilder.DropForeignKey(name: "FK_VaultMovements_Vaults_TenantId_VaultId", table: "VaultMovements");

            migrationBuilder.DropForeignKey(name: "FK_Vaults_Stores_TenantId_StoreId", table: "Vaults");

            migrationBuilder.DropForeignKey(
                name: "FK_VaultTransactions_Vaults_TenantId_VaultId",
                table: "VaultTransactions"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_VaultTransferItems_VaultTransfers_TenantId_VaultTransferId",
                table: "VaultTransferItems"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_VaultTransfers_Vaults_TenantId_SourceVaultId",
                table: "VaultTransfers"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_VaultTransfers_Vaults_TenantId_TargetVaultId",
                table: "VaultTransfers"
            );

            migrationBuilder.DropUniqueConstraint(name: "AK_WhatsAppCustomers_TenantId_Id", table: "WhatsAppCustomers");

            migrationBuilder.DropUniqueConstraint(name: "AK_VaultTransfers_TenantId_Id", table: "VaultTransfers");

            migrationBuilder.DropIndex(name: "IX_VaultTransfers_TenantId_SourceVaultId", table: "VaultTransfers");

            migrationBuilder.DropIndex(name: "IX_VaultTransfers_TenantId_TargetVaultId", table: "VaultTransfers");

            migrationBuilder.DropIndex(
                name: "IX_VaultTransferItems_TenantId_VaultTransferId",
                table: "VaultTransferItems"
            );

            migrationBuilder.DropIndex(name: "IX_VaultTransactions_TenantId_VaultId", table: "VaultTransactions");

            migrationBuilder.DropIndex(name: "IX_VaultMovements_TenantId_VaultId", table: "VaultMovements");

            migrationBuilder.DropUniqueConstraint(name: "AK_VaultCounts_TenantId_Id", table: "VaultCounts");

            migrationBuilder.DropIndex(name: "IX_VaultCounts_TenantId_VaultId", table: "VaultCounts");

            migrationBuilder.DropIndex(name: "IX_VaultCountLines_TenantId_VaultCountId", table: "VaultCountLines");

            migrationBuilder.DropIndex(name: "IX_VaultBalances_TenantId_VaultId", table: "VaultBalances");

            migrationBuilder.DropIndex(
                name: "IX_TransferRequestItems_TenantId_ProductId",
                table: "TransferRequestItems"
            );

            migrationBuilder.DropIndex(name: "IX_TrackedOrders_TenantId_CustomerId", table: "TrackedOrders");

            migrationBuilder.DropIndex(
                name: "IX_TrackedOrderLines_TenantId_CatalogProductId",
                table: "TrackedOrderLines"
            );

            migrationBuilder.DropIndex(
                name: "IX_TrackedOrderLines_TenantId_ProductionStageId",
                table: "TrackedOrderLines"
            );

            migrationBuilder.DropUniqueConstraint(
                name: "AK_SubscriptionPeriods_TenantId_Id",
                table: "SubscriptionPeriods"
            );

            migrationBuilder.DropUniqueConstraint(name: "AK_Stores_TenantId_Id", table: "Stores");

            migrationBuilder.DropIndex(name: "IX_StockPurchases_TenantId_StoreId", table: "StockPurchases");

            migrationBuilder.DropIndex(name: "IX_StockPurchases_TenantId_VaultId", table: "StockPurchases");

            migrationBuilder.DropIndex(
                name: "IX_SaleDocumentTenders_TenantId_SettlementVaultId",
                table: "SaleDocumentTenders"
            );

            migrationBuilder.DropIndex(
                name: "IX_SaleDocuments_TenantId_IdentityVerificationId",
                table: "SaleDocuments"
            );

            migrationBuilder.DropIndex(name: "IX_SaleDocuments_TenantId_StoreId", table: "SaleDocuments");

            migrationBuilder.DropIndex(name: "IX_SaleDocuments_TenantId_VaultId", table: "SaleDocuments");

            migrationBuilder.DropIndex(name: "IX_SaleDocumentItems_TenantId_ProductId", table: "SaleDocumentItems");

            migrationBuilder.DropUniqueConstraint(name: "AK_ProductionStages_TenantId_Id", table: "ProductionStages");

            migrationBuilder.DropIndex(name: "IX_Payments_TenantId_SubscriptionPeriodId", table: "Payments");

            migrationBuilder.DropUniqueConstraint(name: "AK_OrderProductKinds_TenantId_Id", table: "OrderProductKinds");

            migrationBuilder.DropIndex(name: "IX_OrderCatalogProducts_TenantId_KindId", table: "OrderCatalogProducts");

            migrationBuilder.DropIndex(
                name: "IX_InventoryStockDetails_TenantId_ProductId",
                table: "InventoryStockDetails"
            );

            migrationBuilder.DropUniqueConstraint(
                name: "AK_IdentityVerifications_TenantId_Id",
                table: "IdentityVerifications"
            );

            migrationBuilder.DropUniqueConstraint(name: "AK_CurrentAccounts_TenantId_Id", table: "CurrentAccounts");

            migrationBuilder.DropIndex(name: "IX_CurrentAccounts_TenantId_CounterpartyId", table: "CurrentAccounts");

            migrationBuilder.DropIndex(
                name: "IX_CurrentAccountEntries_TenantId_CurrentAccountId",
                table: "CurrentAccountEntries"
            );

            migrationBuilder.DropIndex(
                name: "IX_CurrentAccountEntries_TenantId_IdentityVerificationId",
                table: "CurrentAccountEntries"
            );

            migrationBuilder.DropIndex(
                name: "IX_CurrentAccountBalances_TenantId_CurrentAccountId",
                table: "CurrentAccountBalances"
            );

            migrationBuilder.DropIndex(name: "IX_CreditTransactions_TenantId_LotId", table: "CreditTransactions");

            migrationBuilder.DropUniqueConstraint(name: "AK_CreditLots_TenantId_Id", table: "CreditLots");

            migrationBuilder.DropIndex(
                name: "IX_CounterpartySpecialDates_TenantId_CounterpartyId",
                table: "CounterpartySpecialDates"
            );

            migrationBuilder.DropIndex(
                name: "IX_CounterpartyNotes_TenantId_CounterpartyId",
                table: "CounterpartyNotes"
            );

            migrationBuilder.DropIndex(
                name: "IX_CounterpartyMeasurements_TenantId_CounterpartyId",
                table: "CounterpartyMeasurements"
            );

            migrationBuilder.DropUniqueConstraint(name: "AK_AiStudioJobs_TenantId_Id", table: "AiStudioJobs");

            migrationBuilder.DropIndex(name: "IX_AiStudioAssets_TenantId_JobId", table: "AiStudioAssets");

            migrationBuilder.CreateIndex(
                name: "IX_VaultTransfers_TenantId",
                table: "VaultTransfers",
                column: "TenantId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_VaultTransferItems_TenantId",
                table: "VaultTransferItems",
                column: "TenantId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_VaultTransactions_TenantId",
                table: "VaultTransactions",
                column: "TenantId"
            );

            migrationBuilder.CreateIndex(name: "IX_Vaults_StoreId", table: "Vaults", column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_VaultMovements_TenantId",
                table: "VaultMovements",
                column: "TenantId"
            );

            migrationBuilder.CreateIndex(name: "IX_VaultCounts_TenantId", table: "VaultCounts", column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_VaultCountLines_TenantId",
                table: "VaultCountLines",
                column: "TenantId"
            );

            migrationBuilder.CreateIndex(name: "IX_VaultBalances_TenantId", table: "VaultBalances", column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_TransferRequests_SourceStoreId",
                table: "TransferRequests",
                column: "SourceStoreId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_TransferRequests_TargetStoreId",
                table: "TransferRequests",
                column: "TargetStoreId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_TransferRequestItems_ProductId",
                table: "TransferRequestItems",
                column: "ProductId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrders_CustomerId",
                table: "TrackedOrders",
                column: "CustomerId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderLines_CatalogProductId",
                table: "TrackedOrderLines",
                column: "CatalogProductId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderLines_ProductionStageId",
                table: "TrackedOrderLines",
                column: "ProductionStageId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_StockPurchases_CounterpartyId",
                table: "StockPurchases",
                column: "CounterpartyId"
            );

            migrationBuilder.CreateIndex(name: "IX_StockPurchases_StoreId", table: "StockPurchases", column: "StoreId");

            migrationBuilder.CreateIndex(name: "IX_StockPurchases_VaultId", table: "StockPurchases", column: "VaultId");

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocumentTenders_SettlementVaultId",
                table: "SaleDocumentTenders",
                column: "SettlementVaultId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocuments_CounterpartyId",
                table: "SaleDocuments",
                column: "CounterpartyId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocuments_IdentityVerificationId",
                table: "SaleDocuments",
                column: "IdentityVerificationId"
            );

            migrationBuilder.CreateIndex(name: "IX_SaleDocuments_StoreId", table: "SaleDocuments", column: "StoreId");

            migrationBuilder.CreateIndex(name: "IX_Products_StoreId", table: "Products", column: "StoreId");

            migrationBuilder.CreateIndex(name: "IX_PriceScreens_StoreId", table: "PriceScreens", column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_Payments_SubscriptionPeriodId",
                table: "Payments",
                column: "SubscriptionPeriodId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_OrderProductGroups_KindId",
                table: "OrderProductGroups",
                column: "KindId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_OrderCatalogProducts_KindId",
                table: "OrderCatalogProducts",
                column: "KindId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_SaleDocumentId",
                table: "Invoices",
                column: "SaleDocumentId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStocks_StoreId",
                table: "InventoryStocks",
                column: "StoreId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockDetails_ProductId",
                table: "InventoryStockDetails",
                column: "ProductId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_IdentityVerifications_CounterpartyId",
                table: "IdentityVerifications",
                column: "CounterpartyId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_FreezeListScreenings_CounterpartyId",
                table: "FreezeListScreenings",
                column: "CounterpartyId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_FreezeListMatches_CounterpartyId",
                table: "FreezeListMatches",
                column: "CounterpartyId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_CurrentAccounts_CounterpartyId",
                table: "CurrentAccounts",
                column: "CounterpartyId",
                unique: true,
                filter: "[IsDeleted] = 0"
            );

            migrationBuilder.CreateIndex(
                name: "IX_CurrentAccounts_TenantId",
                table: "CurrentAccounts",
                column: "TenantId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_CurrentAccountEntries_IdentityVerificationId",
                table: "CurrentAccountEntries",
                column: "IdentityVerificationId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_CurrentAccountEntries_TenantId",
                table: "CurrentAccountEntries",
                column: "TenantId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_CurrentAccountBalances_TenantId",
                table: "CurrentAccountBalances",
                column: "TenantId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_CreditTransactions_LotId",
                table: "CreditTransactions",
                column: "LotId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_CounterpartyNotes_TenantId",
                table: "CounterpartyNotes",
                column: "TenantId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_CounterpartyMeasurements_TenantId",
                table: "CounterpartyMeasurements",
                column: "TenantId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_CardCommissionRates_VaultId",
                table: "CardCommissionRates",
                column: "VaultId"
            );

            migrationBuilder.CreateIndex(name: "IX_AiStudioJobs_TenantId", table: "AiStudioJobs", column: "TenantId");

            migrationBuilder.CreateIndex(name: "IX_AiStudioAssets_JobId", table: "AiStudioAssets", column: "JobId");

            migrationBuilder.AddForeignKey(
                name: "FK_AiStudioAssets_AiStudioJobs_JobId",
                table: "AiStudioAssets",
                column: "JobId",
                principalTable: "AiStudioJobs",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CardCommissionRates_Vaults_VaultId",
                table: "CardCommissionRates",
                column: "VaultId",
                principalTable: "Vaults",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CounterpartyMeasurements_Counterparties_CounterpartyId",
                table: "CounterpartyMeasurements",
                column: "CounterpartyId",
                principalTable: "Counterparties",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CounterpartyNotes_Counterparties_CounterpartyId",
                table: "CounterpartyNotes",
                column: "CounterpartyId",
                principalTable: "Counterparties",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CounterpartySpecialDates_Counterparties_CounterpartyId",
                table: "CounterpartySpecialDates",
                column: "CounterpartyId",
                principalTable: "Counterparties",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CreditTransactions_CreditLots_LotId",
                table: "CreditTransactions",
                column: "LotId",
                principalTable: "CreditLots",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CurrentAccountBalances_CurrentAccounts_CurrentAccountId",
                table: "CurrentAccountBalances",
                column: "CurrentAccountId",
                principalTable: "CurrentAccounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CurrentAccountEntries_CurrentAccounts_CurrentAccountId",
                table: "CurrentAccountEntries",
                column: "CurrentAccountId",
                principalTable: "CurrentAccounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CurrentAccountEntries_IdentityVerifications_IdentityVerificationId",
                table: "CurrentAccountEntries",
                column: "IdentityVerificationId",
                principalTable: "IdentityVerifications",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_CurrentAccounts_Counterparties_CounterpartyId",
                table: "CurrentAccounts",
                column: "CounterpartyId",
                principalTable: "Counterparties",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_FreezeListMatches_Counterparties_CounterpartyId",
                table: "FreezeListMatches",
                column: "CounterpartyId",
                principalTable: "Counterparties",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_FreezeListScreenings_Counterparties_CounterpartyId",
                table: "FreezeListScreenings",
                column: "CounterpartyId",
                principalTable: "Counterparties",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_IdentityVerifications_Counterparties_CounterpartyId",
                table: "IdentityVerifications",
                column: "CounterpartyId",
                principalTable: "Counterparties",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryStockDetails_Products_ProductId",
                table: "InventoryStockDetails",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryStocks_Stores_StoreId",
                table: "InventoryStocks",
                column: "StoreId",
                principalTable: "Stores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_Invoices_SaleDocuments_SaleDocumentId",
                table: "Invoices",
                column: "SaleDocumentId",
                principalTable: "SaleDocuments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_OrderCatalogProducts_OrderProductKinds_KindId",
                table: "OrderCatalogProducts",
                column: "KindId",
                principalTable: "OrderProductKinds",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_OrderProductGroups_OrderProductKinds_KindId",
                table: "OrderProductGroups",
                column: "KindId",
                principalTable: "OrderProductKinds",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_Payments_SubscriptionPeriods_SubscriptionPeriodId",
                table: "Payments",
                column: "SubscriptionPeriodId",
                principalTable: "SubscriptionPeriods",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull
            );

            migrationBuilder.AddForeignKey(
                name: "FK_PriceScreens_Stores_StoreId",
                table: "PriceScreens",
                column: "StoreId",
                principalTable: "Stores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_Products_Stores_StoreId",
                table: "Products",
                column: "StoreId",
                principalTable: "Stores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SaleDocumentItems_Products_ProductId",
                table: "SaleDocumentItems",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SaleDocuments_Counterparties_CounterpartyId",
                table: "SaleDocuments",
                column: "CounterpartyId",
                principalTable: "Counterparties",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SaleDocuments_IdentityVerifications_IdentityVerificationId",
                table: "SaleDocuments",
                column: "IdentityVerificationId",
                principalTable: "IdentityVerifications",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SaleDocuments_Stores_StoreId",
                table: "SaleDocuments",
                column: "StoreId",
                principalTable: "Stores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SaleDocuments_Vaults_VaultId",
                table: "SaleDocuments",
                column: "VaultId",
                principalTable: "Vaults",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SaleDocumentTenders_Vaults_SettlementVaultId",
                table: "SaleDocumentTenders",
                column: "SettlementVaultId",
                principalTable: "Vaults",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_StockPurchases_Counterparties_CounterpartyId",
                table: "StockPurchases",
                column: "CounterpartyId",
                principalTable: "Counterparties",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_StockPurchases_Stores_StoreId",
                table: "StockPurchases",
                column: "StoreId",
                principalTable: "Stores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_StockPurchases_Vaults_VaultId",
                table: "StockPurchases",
                column: "VaultId",
                principalTable: "Vaults",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_TrackedOrderLines_OrderCatalogProducts_CatalogProductId",
                table: "TrackedOrderLines",
                column: "CatalogProductId",
                principalTable: "OrderCatalogProducts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_TrackedOrderLines_ProductionStages_ProductionStageId",
                table: "TrackedOrderLines",
                column: "ProductionStageId",
                principalTable: "ProductionStages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_TrackedOrders_TrackedOrders_SourceOrderId",
                table: "TrackedOrders",
                column: "SourceOrderId",
                principalTable: "TrackedOrders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_TrackedOrders_WhatsAppCustomers_CustomerId",
                table: "TrackedOrders",
                column: "CustomerId",
                principalTable: "WhatsAppCustomers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequestItems_Products_ProductId",
                table: "TransferRequestItems",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id"
            );

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequests_Stores_SourceStoreId",
                table: "TransferRequests",
                column: "SourceStoreId",
                principalTable: "Stores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequests_Stores_TargetStoreId",
                table: "TransferRequests",
                column: "TargetStoreId",
                principalTable: "Stores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_VaultBalances_Vaults_VaultId",
                table: "VaultBalances",
                column: "VaultId",
                principalTable: "Vaults",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_VaultCountLines_VaultCounts_VaultCountId",
                table: "VaultCountLines",
                column: "VaultCountId",
                principalTable: "VaultCounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_VaultCounts_Vaults_VaultId",
                table: "VaultCounts",
                column: "VaultId",
                principalTable: "Vaults",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_VaultMovements_Vaults_VaultId",
                table: "VaultMovements",
                column: "VaultId",
                principalTable: "Vaults",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_Vaults_Stores_StoreId",
                table: "Vaults",
                column: "StoreId",
                principalTable: "Stores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_VaultTransactions_Vaults_VaultId",
                table: "VaultTransactions",
                column: "VaultId",
                principalTable: "Vaults",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_VaultTransferItems_VaultTransfers_VaultTransferId",
                table: "VaultTransferItems",
                column: "VaultTransferId",
                principalTable: "VaultTransfers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_VaultTransfers_Vaults_SourceVaultId",
                table: "VaultTransfers",
                column: "SourceVaultId",
                principalTable: "Vaults",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_VaultTransfers_Vaults_TargetVaultId",
                table: "VaultTransfers",
                column: "TargetVaultId",
                principalTable: "Vaults",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict
            );
        }
    }
}
