using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class DropRedundantTenantAndStatusIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TransferRequests_TenantId",
                table: "TransferRequests");

            migrationBuilder.DropIndex(
                name: "IX_TenantCategorySettings_TenantId",
                table: "TenantCategorySettings");

            migrationBuilder.DropIndex(
                name: "IX_Stores_TenantId",
                table: "Stores");

            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Payments_TenantId",
                table: "Payments");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_TenantId",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_InventoryStocks_TenantId",
                table: "InventoryStocks");

            migrationBuilder.DropIndex(
                name: "IX_CreditTransactions_TenantId",
                table: "CreditTransactions");

            migrationBuilder.DropIndex(
                name: "IX_CreditLots_TenantId",
                table: "CreditLots");

            migrationBuilder.DropIndex(
                name: "IX_AiStudioJobs_Status",
                table: "AiStudioJobs");

            migrationBuilder.DropIndex(
                name: "IX_AiStudioAssets_TenantId",
                table: "AiStudioAssets");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_TransferRequests_TenantId",
                table: "TransferRequests",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_TenantCategorySettings_TenantId",
                table: "TenantCategorySettings",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Stores_TenantId",
                table: "Stores",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId",
                table: "Products",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Payments_TenantId",
                table: "Payments",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_TenantId",
                table: "Notifications",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStocks_TenantId",
                table: "InventoryStocks",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_CreditTransactions_TenantId",
                table: "CreditTransactions",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_CreditLots_TenantId",
                table: "CreditLots",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioJobs_Status",
                table: "AiStudioJobs",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioAssets_TenantId",
                table: "AiStudioAssets",
                column: "TenantId");
        }
    }
}
