using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemoveRedundantTenantIdFromInventoryChildTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_InventoryStockProductSnapshots_TenantId",
                table: "InventoryStockProductSnapshots");

            migrationBuilder.DropIndex(
                name: "IX_InventoryStockDetails_TenantId",
                table: "InventoryStockDetails");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "InventoryStockProductSnapshots");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "InventoryStockDetails");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "TenantId",
                table: "InventoryStockProductSnapshots",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "TenantId",
                table: "InventoryStockDetails",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockProductSnapshots_TenantId",
                table: "InventoryStockProductSnapshots",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockDetails_TenantId",
                table: "InventoryStockDetails",
                column: "TenantId");
        }
    }
}
