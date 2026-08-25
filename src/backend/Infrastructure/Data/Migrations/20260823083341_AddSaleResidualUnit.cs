using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSaleResidualUnit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CurrentAccountRate",
                table: "SaleDocuments",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CurrentAccountUnit",
                table: "SaleDocuments",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<decimal>(
                name: "CurrentAccountUnitAmount",
                table: "SaleDocuments",
                type: "decimal(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            // Every fiş written before this migration carried its residual in the document's own
            // money — grams were not an option. The column defaults say lira and zero, which is right
            // for a new row and wrong for an old one, so the old ones are told what they already were.
            // DisplayCurrency and SettlementUnit share their numeric values for exactly this reason.
            migrationBuilder.Sql(
                """
                UPDATE SaleDocuments
                SET CurrentAccountUnit = Currency,
                    CurrentAccountUnitAmount = CurrentAccountAmount;
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CurrentAccountRate",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "CurrentAccountUnit",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "CurrentAccountUnitAmount",
                table: "SaleDocuments");
        }
    }
}
