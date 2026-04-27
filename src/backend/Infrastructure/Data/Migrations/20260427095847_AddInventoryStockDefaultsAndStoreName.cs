using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddInventoryStockDefaultsAndStoreName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Backfill existing NULL UnknownCount rows so the NOT NULL conversion succeeds.
            migrationBuilder.Sql("UPDATE dbo.InventoryStocks SET UnknownCount = 0 WHERE UnknownCount IS NULL;");

            migrationBuilder.AlterColumn<int>(
                name: "UnknownCount",
                table: "InventoryStocks",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true
            );

            migrationBuilder.AlterColumn<int>(
                name: "SurplusCount",
                table: "InventoryStocks",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int"
            );

            migrationBuilder.AlterColumn<int>(
                name: "StockAtCount",
                table: "InventoryStocks",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int"
            );

            migrationBuilder.AlterColumn<int>(
                name: "MissingCount",
                table: "InventoryStocks",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int"
            );

            migrationBuilder.AlterColumn<int>(
                name: "FoundCount",
                table: "InventoryStocks",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int"
            );

            migrationBuilder.AddColumn<string>(
                name: "StoreName",
                table: "InventoryStocks",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: ""
            );

            // Backfill StoreName from the live Stores table for existing scan sessions.
            // Hard-deleted stores leave StoreName = '' (acceptable historical "unknown").
            migrationBuilder.Sql(
                """
                UPDATE i
                SET    i.StoreName = s.Name
                FROM   dbo.InventoryStocks i
                JOIN   dbo.Stores         s ON s.Id = i.StoreId
                WHERE  i.StoreName = N'';
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "StoreName", table: "InventoryStocks");

            migrationBuilder.AlterColumn<int>(
                name: "UnknownCount",
                table: "InventoryStocks",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int",
                oldDefaultValue: 0
            );

            migrationBuilder.AlterColumn<int>(
                name: "SurplusCount",
                table: "InventoryStocks",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldDefaultValue: 0
            );

            migrationBuilder.AlterColumn<int>(
                name: "StockAtCount",
                table: "InventoryStocks",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldDefaultValue: 0
            );

            migrationBuilder.AlterColumn<int>(
                name: "MissingCount",
                table: "InventoryStocks",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldDefaultValue: 0
            );

            migrationBuilder.AlterColumn<int>(
                name: "FoundCount",
                table: "InventoryStocks",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldDefaultValue: 0
            );
        }
    }
}
