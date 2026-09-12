using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddHasProfitAndVaultSeal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PureGoldRate",
                table: "VaultMovements",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PureGoldValue",
                table: "VaultMovements",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ProfitPureGoldGrams",
                table: "SaleDocumentTenders",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PureGoldValue",
                table: "SaleDocumentTenders",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "StandardAmount",
                table: "SaleDocumentTenders",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CostPureGold",
                table: "SaleDocuments",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ItemProfitPureGold",
                table: "SaleDocuments",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "PureGoldRate",
                table: "SaleDocuments",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RealizedPureGold",
                table: "SaleDocuments",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TargetPureGold",
                table: "SaleDocuments",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TenderProfitPureGold",
                table: "SaleDocuments",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<short>(
                name: "UncostedLineCount",
                table: "SaleDocuments",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0);

            migrationBuilder.AddColumn<decimal>(
                name: "CostPureGoldGrams",
                table: "SaleDocumentItems",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ProfitPureGoldGrams",
                table: "SaleDocumentItems",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RealizedPureGoldGrams",
                table: "SaleDocumentItems",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TargetPureGoldGrams",
                table: "SaleDocumentItems",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PureGoldRate",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "PureGoldValue",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "ProfitPureGoldGrams",
                table: "SaleDocumentTenders");

            migrationBuilder.DropColumn(
                name: "PureGoldValue",
                table: "SaleDocumentTenders");

            migrationBuilder.DropColumn(
                name: "StandardAmount",
                table: "SaleDocumentTenders");

            migrationBuilder.DropColumn(
                name: "CostPureGold",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "ItemProfitPureGold",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "PureGoldRate",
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

            migrationBuilder.DropColumn(
                name: "TargetPureGoldGrams",
                table: "SaleDocumentItems");
        }
    }
}
