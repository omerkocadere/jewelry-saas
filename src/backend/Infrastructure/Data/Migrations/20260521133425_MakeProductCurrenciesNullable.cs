using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class MakeProductCurrenciesNullable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Make the columns nullable first (removes NOT NULL + DEFAULT constraints).
            migrationBuilder.AlterColumn<int>(
                name: "SoldCurrencyCode",
                table: "Products",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int",
                oldDefaultValue: 0
            );

            migrationBuilder.AlterColumn<int>(
                name: "FixedCostCurrency",
                table: "Products",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int",
                oldDefaultValue: 0
            );

            // 2. Convert existing sentinel 0 (DisplayCurrency.None) to NULL now that columns allow it.
            // SoldCurrencyCode = 0 means "not sold yet" — should be NULL.
            // FixedCostCurrency = 0 means "GramBased product, no fixed cost" — should be NULL.
            migrationBuilder.Sql("UPDATE \"Products\" SET \"SoldCurrencyCode\" = NULL WHERE \"SoldCurrencyCode\" = 0");
            migrationBuilder.Sql(
                "UPDATE \"Products\" SET \"FixedCostCurrency\" = NULL WHERE \"FixedCostCurrency\" = 0"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "SoldCurrencyCode",
                table: "Products",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true
            );

            migrationBuilder.AlterColumn<int>(
                name: "FixedCostCurrency",
                table: "Products",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true
            );
        }
    }
}
