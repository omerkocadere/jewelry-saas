using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class VaultKindAndSettledQuantity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "StoreId",
                table: "Vaults",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<int>(
                name: "Currency",
                table: "Vaults",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Iban",
                table: "Vaults",
                type: "nvarchar(34)",
                maxLength: 34,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "Vaults",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AlterColumn<decimal>(
                name: "PureGoldCost",
                table: "VaultAssetPositions",
                type: "decimal(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(12,3)",
                oldPrecision: 12,
                oldScale: 3);

            migrationBuilder.AddColumn<decimal>(
                name: "SettledQuantity",
                table: "SaleDocumentTenders",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            // Every tender written before this column existed settled at its own quantity: a card
            // reached no vault at all, and on everything that did reach one the bank took nothing, so
            // the net and the typed figure were the same number. Zero would say those lines moved
            // nothing, which is the one reading that is false for all of them.
            migrationBuilder.Sql("UPDATE [SaleDocumentTenders] SET [SettledQuantity] = [Quantity];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Currency",
                table: "Vaults");

            migrationBuilder.DropColumn(
                name: "Iban",
                table: "Vaults");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "Vaults");

            migrationBuilder.DropColumn(
                name: "SettledQuantity",
                table: "SaleDocumentTenders");

            migrationBuilder.AlterColumn<int>(
                name: "StoreId",
                table: "Vaults",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "PureGoldCost",
                table: "VaultAssetPositions",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,6)",
                oldPrecision: 18,
                oldScale: 6);
        }
    }
}
