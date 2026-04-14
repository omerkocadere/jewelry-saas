using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddInventoryStockCompositeIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_InventoryStocks_TenantId_StoreId",
                table: "InventoryStocks");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStocks_TenantId_StoreId_Created",
                table: "InventoryStocks",
                columns: new[] { "TenantId", "StoreId", "Created" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_InventoryStocks_TenantId_StoreId_Created",
                table: "InventoryStocks");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStocks_TenantId_StoreId",
                table: "InventoryStocks",
                columns: new[] { "TenantId", "StoreId" });
        }
    }
}
