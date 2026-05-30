using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class UseProductCodeForQrScan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_InventoryStockDetails_InventoryStockId_EPC",
                table: "InventoryStockDetails");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockDetails_InventoryStockId_EPC",
                table: "InventoryStockDetails",
                columns: new[] { "InventoryStockId", "EPC" },
                unique: true,
                filter: "EPC <> ''");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_InventoryStockDetails_InventoryStockId_EPC",
                table: "InventoryStockDetails");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockDetails_InventoryStockId_EPC",
                table: "InventoryStockDetails",
                columns: new[] { "InventoryStockId", "EPC" },
                unique: true);
        }
    }
}
