using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class MakeEpcNullable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_InventoryStockDetails_InventoryStockId_EPC",
                table: "InventoryStockDetails"
            );

            migrationBuilder.AlterColumn<string>(
                name: "EPC",
                table: "InventoryStockDetails",
                type: "varchar(200)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "varchar(200)"
            );

            // Convert empty-string EPC values to NULL after making the column nullable.
            // QR scan rows were inserted with EPC = '' (old default); the new filtered unique
            // index ([EPC] IS NOT NULL) requires NULLs for QR rows so multiple scans per session
            // don't violate uniqueness.
            migrationBuilder.Sql("UPDATE [InventoryStockDetails] SET [EPC] = NULL WHERE [EPC] = ''");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockDetails_InventoryStockId_EPC",
                table: "InventoryStockDetails",
                columns: new[] { "InventoryStockId", "EPC" },
                unique: true,
                filter: "[EPC] IS NOT NULL"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_InventoryStockDetails_InventoryStockId_EPC",
                table: "InventoryStockDetails"
            );

            migrationBuilder.AlterColumn<string>(
                name: "EPC",
                table: "InventoryStockDetails",
                type: "varchar(200)",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "varchar(200)",
                oldNullable: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockDetails_InventoryStockId_EPC",
                table: "InventoryStockDetails",
                columns: new[] { "InventoryStockId", "EPC" },
                unique: true,
                filter: "EPC <> ''"
            );
        }
    }
}
