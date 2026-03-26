using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class NoneEnumSentinels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // DATA MIGRATION — must run before schema changes.
            // DisplayCurrency values shift: None=0 is the new sentinel; TRY 0→1, USD 1→2, EUR 2→3.
            // Purity values are unchanged (8, 10, 14 … 999); only NULLs become 0 (Karat.None).

            // Shift all existing tenant preferred-currency values by +1.
            migrationBuilder.Sql("UPDATE Tenants SET PreferredCurrency = PreferredCurrency + 1;");

            // Shift all existing non-null product fixed-cost currency values by +1.
            migrationBuilder.Sql(
                "UPDATE Products SET FixedCostCurrency = FixedCostCurrency + 1 WHERE FixedCostCurrency IS NOT NULL;"
            );

            // Set NULL FixedCostCurrency to 0 (DisplayCurrency.None — GramBased sentinel).
            migrationBuilder.Sql("UPDATE Products SET FixedCostCurrency = 0 WHERE FixedCostCurrency IS NULL;");

            // Set NULL Purity to 0 (Karat.None — FixedCost sentinel).
            migrationBuilder.Sql("UPDATE Products SET Purity = 0 WHERE Purity IS NULL;");

            migrationBuilder.AlterColumn<int>(
                name: "PreferredCurrency",
                table: "Tenants",
                type: "int",
                nullable: false,
                defaultValue: 1,
                oldClrType: typeof(int),
                oldType: "int",
                oldDefaultValue: 0
            );

            migrationBuilder.AlterColumn<int>(
                name: "Purity",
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

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Schema changes first: make columns nullable again so we can set them to NULL.
            migrationBuilder.AlterColumn<int>(
                name: "Purity",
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

            // DATA MIGRATION (reversal) — runs after product columns are nullable again.

            // Restore NULL Purity for FixedCost products (sentinel 0 → NULL).
            migrationBuilder.Sql("UPDATE Products SET Purity = NULL WHERE Purity = 0;");

            // Restore NULL FixedCostCurrency for GramBased products (sentinel 0 → NULL).
            migrationBuilder.Sql("UPDATE Products SET FixedCostCurrency = NULL WHERE FixedCostCurrency = 0;");

            // Shift non-null FixedCostCurrency values back by -1 (TRY 1→0, USD 2→1, EUR 3→2).
            migrationBuilder.Sql(
                "UPDATE Products SET FixedCostCurrency = FixedCostCurrency - 1 WHERE FixedCostCurrency IS NOT NULL;"
            );

            // Restore PreferredCurrency default to 0 (old TRY value).
            migrationBuilder.AlterColumn<int>(
                name: "PreferredCurrency",
                table: "Tenants",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldDefaultValue: 1
            );

            // Shift all tenant preferred-currency values back by -1.
            migrationBuilder.Sql("UPDATE Tenants SET PreferredCurrency = PreferredCurrency - 1;");
        }
    }
}
