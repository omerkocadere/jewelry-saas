using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddInventoryStockWeightTotals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "FoundGrossWeightTotal",
                table: "InventoryStocks",
                type: "decimal(9,3)",
                precision: 9,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "MissingGrossWeightTotal",
                table: "InventoryStocks",
                type: "decimal(9,3)",
                precision: 9,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "StockGrossWeightTotal",
                table: "InventoryStocks",
                type: "decimal(9,3)",
                precision: 9,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "SurplusGrossWeightTotal",
                table: "InventoryStocks",
                type: "decimal(9,3)",
                precision: 9,
                scale: 3,
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FoundGrossWeightTotal",
                table: "InventoryStocks");

            migrationBuilder.DropColumn(
                name: "MissingGrossWeightTotal",
                table: "InventoryStocks");

            migrationBuilder.DropColumn(
                name: "StockGrossWeightTotal",
                table: "InventoryStocks");

            migrationBuilder.DropColumn(
                name: "SurplusGrossWeightTotal",
                table: "InventoryStocks");
        }
    }
}
