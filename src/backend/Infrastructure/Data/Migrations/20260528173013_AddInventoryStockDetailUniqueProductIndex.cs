using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddInventoryStockDetailUniqueProductIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Remove duplicate (InventoryStockId, ProductId) rows created before this constraint
            // was in place. Keep the row with the lowest Id — all others are discarded.
            migrationBuilder.Sql(
                """
                DELETE d
                FROM InventoryStockDetails d
                WHERE d.Id NOT IN (
                    SELECT MIN(Id)
                    FROM InventoryStockDetails
                    GROUP BY InventoryStockId, ProductId
                );
                """
            );

            migrationBuilder.DropIndex(
                name: "IX_InventoryStockDetails_InventoryStockId_ProductId",
                table: "InventoryStockDetails"
            );

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockDetails_InventoryStockId_ProductId",
                table: "InventoryStockDetails",
                columns: new[] { "InventoryStockId", "ProductId" },
                unique: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_InventoryStockDetails_InventoryStockId_ProductId",
                table: "InventoryStockDetails"
            );

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockDetails_InventoryStockId_ProductId",
                table: "InventoryStockDetails",
                columns: new[] { "InventoryStockId", "ProductId" }
            );
        }
    }
}
