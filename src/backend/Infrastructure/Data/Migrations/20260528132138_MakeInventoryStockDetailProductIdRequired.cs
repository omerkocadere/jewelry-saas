using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class MakeInventoryStockDetailProductIdRequired : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Safety: purge any legacy NULL rows before making the column NOT NULL.
            // ProductId = NULL means the RFID tag could not be resolved — these rows
            // are now discarded at the SP layer (INNER JOIN). Leaving them would cause
            // the ALTER COLUMN to fail (FK = 0 doesn't exist) or silently corrupt data.
            migrationBuilder.Sql(
                "DELETE FROM [InventoryStockDetails] WHERE [ProductId] IS NULL;");

            migrationBuilder.AlterColumn<int>(
                name: "ProductId",
                table: "InventoryStockDetails",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "ProductId",
                table: "InventoryStockDetails",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");
        }
    }
}
