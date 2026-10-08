using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// The card of either kind — customer, wholesaler or workshop — is a counterparty, and its tables and
    /// columns say so.
    /// </summary>
    /// <remarks>
    /// A rename, not a rebuild. EF cannot tell a renamed entity from a dropped one and scaffolds
    /// drop-and-create, which would empty six tables; every table, column, index and constraint is
    /// renamed in place instead, so the rows and the foreign keys that point at them stay as they were.
    /// </remarks>
    public partial class RenameCustomerToCounterparty : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The filter of this index names the column that is about to be renamed, so the index is rebuilt around it.
            migrationBuilder.DropIndex(name: "IX_SaleDocuments_TenantId_CustomerId", table: "SaleDocuments");

            // The six tables, in place.
            migrationBuilder.RenameTable(name: "Customers", newName: "Counterparties");
            migrationBuilder.RenameTable(name: "CustomerTags", newName: "CounterpartyTags");
            migrationBuilder.RenameTable(name: "CustomerMeasurements", newName: "CounterpartyMeasurements");
            migrationBuilder.RenameTable(name: "CustomerNotes", newName: "CounterpartyNotes");
            migrationBuilder.RenameTable(name: "CustomerSpecialDates", newName: "CounterpartySpecialDates");
            migrationBuilder.RenameTable(name: "CustomerTagLinks", newName: "CounterpartyTagLinks");

            // What points at the card.
            migrationBuilder.RenameColumn(name: "CustomerId", table: "StockPurchases", newName: "CounterpartyId");
            migrationBuilder.RenameColumn(name: "CustomerId", table: "SaleDocuments", newName: "CounterpartyId");
            migrationBuilder.RenameColumn(name: "CustomerId", table: "CurrentAccounts", newName: "CounterpartyId");
            migrationBuilder.RenameColumn(name: "CustomerId", table: "CounterpartyMeasurements", newName: "CounterpartyId");
            migrationBuilder.RenameColumn(name: "CustomerId", table: "CounterpartyNotes", newName: "CounterpartyId");
            migrationBuilder.RenameColumn(name: "CustomerId", table: "CounterpartySpecialDates", newName: "CounterpartyId");
            migrationBuilder.RenameColumn(name: "CustomerId", table: "CounterpartyTagLinks", newName: "CounterpartyId");
            migrationBuilder.RenameColumn(name: "CustomerTagId", table: "CounterpartyTagLinks", newName: "CounterpartyTagId");

            // Indexes, so a later migration finds them under the names the model expects.
            migrationBuilder.RenameIndex(name: "IX_StockPurchases_TenantId_CustomerId", table: "StockPurchases", newName: "IX_StockPurchases_TenantId_CounterpartyId");
            migrationBuilder.RenameIndex(name: "IX_StockPurchases_CustomerId", table: "StockPurchases", newName: "IX_StockPurchases_CounterpartyId");
            migrationBuilder.RenameIndex(name: "IX_SaleDocuments_CustomerId", table: "SaleDocuments", newName: "IX_SaleDocuments_CounterpartyId");
            migrationBuilder.RenameIndex(name: "IX_CurrentAccounts_CustomerId", table: "CurrentAccounts", newName: "IX_CurrentAccounts_CounterpartyId");
            migrationBuilder.RenameIndex(name: "IX_Customers_IsDeleted", table: "Counterparties", newName: "IX_Counterparties_IsDeleted");
            migrationBuilder.RenameIndex(name: "IX_Customers_TenantId_Created", table: "Counterparties", newName: "IX_Counterparties_TenantId_Created");
            migrationBuilder.RenameIndex(name: "IX_Customers_TenantId_FullName", table: "Counterparties", newName: "IX_Counterparties_TenantId_FullName");
            migrationBuilder.RenameIndex(name: "IX_Customers_TenantId_PhoneNumber", table: "Counterparties", newName: "IX_Counterparties_TenantId_PhoneNumber");
            migrationBuilder.RenameIndex(name: "IX_CustomerMeasurements_CustomerId_MeasurementType", table: "CounterpartyMeasurements", newName: "IX_CounterpartyMeasurements_CounterpartyId_MeasurementType");
            migrationBuilder.RenameIndex(name: "IX_CustomerMeasurements_TenantId", table: "CounterpartyMeasurements", newName: "IX_CounterpartyMeasurements_TenantId");
            migrationBuilder.RenameIndex(name: "IX_CustomerNotes_CustomerId_Created", table: "CounterpartyNotes", newName: "IX_CounterpartyNotes_CounterpartyId_Created");
            migrationBuilder.RenameIndex(name: "IX_CustomerNotes_IsDeleted", table: "CounterpartyNotes", newName: "IX_CounterpartyNotes_IsDeleted");
            migrationBuilder.RenameIndex(name: "IX_CustomerNotes_TenantId", table: "CounterpartyNotes", newName: "IX_CounterpartyNotes_TenantId");
            migrationBuilder.RenameIndex(name: "IX_CustomerSpecialDates_CustomerId_Kind", table: "CounterpartySpecialDates", newName: "IX_CounterpartySpecialDates_CounterpartyId_Kind");
            migrationBuilder.RenameIndex(name: "IX_CustomerSpecialDates_TenantId_Month_Day", table: "CounterpartySpecialDates", newName: "IX_CounterpartySpecialDates_TenantId_Month_Day");
            migrationBuilder.RenameIndex(name: "IX_CustomerTagLinks_CustomerTagId", table: "CounterpartyTagLinks", newName: "IX_CounterpartyTagLinks_CounterpartyTagId");
            migrationBuilder.RenameIndex(name: "IX_CustomerTags_IsDeleted", table: "CounterpartyTags", newName: "IX_CounterpartyTags_IsDeleted");
            migrationBuilder.RenameIndex(name: "IX_CustomerTags_TenantId", table: "CounterpartyTags", newName: "IX_CounterpartyTags_TenantId");
            migrationBuilder.RenameIndex(name: "IX_CustomerTags_TenantId_Name", table: "CounterpartyTags", newName: "IX_CounterpartyTags_TenantId_Name");

            // Keys and foreign keys: a rename, so no row is checked again and no key is dropped.
            RenameConstraint(migrationBuilder, "PK_Customers", "PK_Counterparties");
            RenameConstraint(migrationBuilder, "PK_CustomerTags", "PK_CounterpartyTags");
            RenameConstraint(migrationBuilder, "PK_CustomerMeasurements", "PK_CounterpartyMeasurements");
            RenameConstraint(migrationBuilder, "PK_CustomerNotes", "PK_CounterpartyNotes");
            RenameConstraint(migrationBuilder, "PK_CustomerSpecialDates", "PK_CounterpartySpecialDates");
            RenameConstraint(migrationBuilder, "PK_CustomerTagLinks", "PK_CounterpartyTagLinks");
            RenameConstraint(migrationBuilder, "FK_CustomerMeasurements_Customers_CustomerId", "FK_CounterpartyMeasurements_Counterparties_CounterpartyId");
            RenameConstraint(migrationBuilder, "FK_CustomerNotes_Customers_CustomerId", "FK_CounterpartyNotes_Counterparties_CounterpartyId");
            RenameConstraint(migrationBuilder, "FK_CustomerSpecialDates_Customers_CustomerId", "FK_CounterpartySpecialDates_Counterparties_CounterpartyId");
            RenameConstraint(migrationBuilder, "FK_CustomerTagLinks_Customers_CustomerId", "FK_CounterpartyTagLinks_Counterparties_CounterpartyId");
            RenameConstraint(migrationBuilder, "FK_CustomerTagLinks_CustomerTags_CustomerTagId", "FK_CounterpartyTagLinks_CounterpartyTags_CounterpartyTagId");
            RenameConstraint(migrationBuilder, "FK_CurrentAccounts_Customers_CustomerId", "FK_CurrentAccounts_Counterparties_CounterpartyId");
            RenameConstraint(migrationBuilder, "FK_SaleDocuments_Customers_CustomerId", "FK_SaleDocuments_Counterparties_CounterpartyId");
            RenameConstraint(migrationBuilder, "FK_StockPurchases_Customers_CustomerId", "FK_StockPurchases_Counterparties_CounterpartyId");

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocuments_TenantId_CounterpartyId",
                table: "SaleDocuments",
                columns: ["TenantId", "CounterpartyId"],
                filter: "[CounterpartyId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_SaleDocuments_TenantId_CounterpartyId", table: "SaleDocuments");

            RenameConstraint(migrationBuilder, "FK_StockPurchases_Counterparties_CounterpartyId", "FK_StockPurchases_Customers_CustomerId");
            RenameConstraint(migrationBuilder, "FK_SaleDocuments_Counterparties_CounterpartyId", "FK_SaleDocuments_Customers_CustomerId");
            RenameConstraint(migrationBuilder, "FK_CurrentAccounts_Counterparties_CounterpartyId", "FK_CurrentAccounts_Customers_CustomerId");
            RenameConstraint(migrationBuilder, "FK_CounterpartyTagLinks_CounterpartyTags_CounterpartyTagId", "FK_CustomerTagLinks_CustomerTags_CustomerTagId");
            RenameConstraint(migrationBuilder, "FK_CounterpartyTagLinks_Counterparties_CounterpartyId", "FK_CustomerTagLinks_Customers_CustomerId");
            RenameConstraint(migrationBuilder, "FK_CounterpartySpecialDates_Counterparties_CounterpartyId", "FK_CustomerSpecialDates_Customers_CustomerId");
            RenameConstraint(migrationBuilder, "FK_CounterpartyNotes_Counterparties_CounterpartyId", "FK_CustomerNotes_Customers_CustomerId");
            RenameConstraint(migrationBuilder, "FK_CounterpartyMeasurements_Counterparties_CounterpartyId", "FK_CustomerMeasurements_Customers_CustomerId");
            RenameConstraint(migrationBuilder, "PK_CounterpartyTagLinks", "PK_CustomerTagLinks");
            RenameConstraint(migrationBuilder, "PK_CounterpartySpecialDates", "PK_CustomerSpecialDates");
            RenameConstraint(migrationBuilder, "PK_CounterpartyNotes", "PK_CustomerNotes");
            RenameConstraint(migrationBuilder, "PK_CounterpartyMeasurements", "PK_CustomerMeasurements");
            RenameConstraint(migrationBuilder, "PK_CounterpartyTags", "PK_CustomerTags");
            RenameConstraint(migrationBuilder, "PK_Counterparties", "PK_Customers");

            migrationBuilder.RenameIndex(name: "IX_CounterpartyTags_TenantId_Name", table: "CounterpartyTags", newName: "IX_CustomerTags_TenantId_Name");
            migrationBuilder.RenameIndex(name: "IX_CounterpartyTags_TenantId", table: "CounterpartyTags", newName: "IX_CustomerTags_TenantId");
            migrationBuilder.RenameIndex(name: "IX_CounterpartyTags_IsDeleted", table: "CounterpartyTags", newName: "IX_CustomerTags_IsDeleted");
            migrationBuilder.RenameIndex(name: "IX_CounterpartyTagLinks_CounterpartyTagId", table: "CounterpartyTagLinks", newName: "IX_CustomerTagLinks_CustomerTagId");
            migrationBuilder.RenameIndex(name: "IX_CounterpartySpecialDates_TenantId_Month_Day", table: "CounterpartySpecialDates", newName: "IX_CustomerSpecialDates_TenantId_Month_Day");
            migrationBuilder.RenameIndex(name: "IX_CounterpartySpecialDates_CounterpartyId_Kind", table: "CounterpartySpecialDates", newName: "IX_CustomerSpecialDates_CustomerId_Kind");
            migrationBuilder.RenameIndex(name: "IX_CounterpartyNotes_TenantId", table: "CounterpartyNotes", newName: "IX_CustomerNotes_TenantId");
            migrationBuilder.RenameIndex(name: "IX_CounterpartyNotes_IsDeleted", table: "CounterpartyNotes", newName: "IX_CustomerNotes_IsDeleted");
            migrationBuilder.RenameIndex(name: "IX_CounterpartyNotes_CounterpartyId_Created", table: "CounterpartyNotes", newName: "IX_CustomerNotes_CustomerId_Created");
            migrationBuilder.RenameIndex(name: "IX_CounterpartyMeasurements_TenantId", table: "CounterpartyMeasurements", newName: "IX_CustomerMeasurements_TenantId");
            migrationBuilder.RenameIndex(name: "IX_CounterpartyMeasurements_CounterpartyId_MeasurementType", table: "CounterpartyMeasurements", newName: "IX_CustomerMeasurements_CustomerId_MeasurementType");
            migrationBuilder.RenameIndex(name: "IX_Counterparties_TenantId_PhoneNumber", table: "Counterparties", newName: "IX_Customers_TenantId_PhoneNumber");
            migrationBuilder.RenameIndex(name: "IX_Counterparties_TenantId_FullName", table: "Counterparties", newName: "IX_Customers_TenantId_FullName");
            migrationBuilder.RenameIndex(name: "IX_Counterparties_TenantId_Created", table: "Counterparties", newName: "IX_Customers_TenantId_Created");
            migrationBuilder.RenameIndex(name: "IX_Counterparties_IsDeleted", table: "Counterparties", newName: "IX_Customers_IsDeleted");
            migrationBuilder.RenameIndex(name: "IX_CurrentAccounts_CounterpartyId", table: "CurrentAccounts", newName: "IX_CurrentAccounts_CustomerId");
            migrationBuilder.RenameIndex(name: "IX_SaleDocuments_CounterpartyId", table: "SaleDocuments", newName: "IX_SaleDocuments_CustomerId");
            migrationBuilder.RenameIndex(name: "IX_StockPurchases_CounterpartyId", table: "StockPurchases", newName: "IX_StockPurchases_CustomerId");
            migrationBuilder.RenameIndex(name: "IX_StockPurchases_TenantId_CounterpartyId", table: "StockPurchases", newName: "IX_StockPurchases_TenantId_CustomerId");

            migrationBuilder.RenameColumn(name: "CounterpartyTagId", table: "CounterpartyTagLinks", newName: "CustomerTagId");
            migrationBuilder.RenameColumn(name: "CounterpartyId", table: "CounterpartyTagLinks", newName: "CustomerId");
            migrationBuilder.RenameColumn(name: "CounterpartyId", table: "CounterpartySpecialDates", newName: "CustomerId");
            migrationBuilder.RenameColumn(name: "CounterpartyId", table: "CounterpartyNotes", newName: "CustomerId");
            migrationBuilder.RenameColumn(name: "CounterpartyId", table: "CounterpartyMeasurements", newName: "CustomerId");
            migrationBuilder.RenameColumn(name: "CounterpartyId", table: "CurrentAccounts", newName: "CustomerId");
            migrationBuilder.RenameColumn(name: "CounterpartyId", table: "SaleDocuments", newName: "CustomerId");
            migrationBuilder.RenameColumn(name: "CounterpartyId", table: "StockPurchases", newName: "CustomerId");

            migrationBuilder.RenameTable(name: "CounterpartyTagLinks", newName: "CustomerTagLinks");
            migrationBuilder.RenameTable(name: "CounterpartySpecialDates", newName: "CustomerSpecialDates");
            migrationBuilder.RenameTable(name: "CounterpartyNotes", newName: "CustomerNotes");
            migrationBuilder.RenameTable(name: "CounterpartyMeasurements", newName: "CustomerMeasurements");
            migrationBuilder.RenameTable(name: "CounterpartyTags", newName: "CustomerTags");
            migrationBuilder.RenameTable(name: "Counterparties", newName: "Customers");

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocuments_TenantId_CustomerId",
                table: "SaleDocuments",
                columns: ["TenantId", "CustomerId"],
                filter: "[CustomerId] IS NOT NULL");
        }

        /// <summary>Primary and foreign keys have no EF operation to rename them; SQL Server renames a constraint as an object.</summary>
        private static void RenameConstraint(MigrationBuilder migrationBuilder, string name, string newName) =>
            migrationBuilder.Sql($"EXEC sp_rename N'[dbo].[{name}]', N'{newName}', N'OBJECT';");
    }
}
