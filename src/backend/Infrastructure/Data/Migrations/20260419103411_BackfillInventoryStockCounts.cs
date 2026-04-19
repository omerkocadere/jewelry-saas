using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class BackfillInventoryStockCounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Backfill null counts for records created before the snapshot feature.
            // Uses the same set algebra logic as the RFID_InsInventoryStock stored procedure.
            migrationBuilder.Sql(
                """
                UPDATE inv
                SET
                    StockAtCount = (
                        SELECT COUNT(*) FROM InventoryStockProductSnapshots
                        WHERE InventoryStockId = inv.Id
                    ),
                    FoundCount = (
                        SELECT COUNT(*) FROM InventoryStockDetails d
                        WHERE d.InventoryStockId = inv.Id
                          AND EXISTS (
                              SELECT 1 FROM InventoryStockProductSnapshots s
                              WHERE s.InventoryStockId = inv.Id AND s.ProductId = d.ProductId
                          )
                    ),
                    MissingCount = (
                        SELECT COUNT(*) FROM InventoryStockProductSnapshots sp
                        WHERE sp.InventoryStockId = inv.Id
                          AND NOT EXISTS (
                              SELECT 1 FROM InventoryStockDetails d
                              WHERE d.InventoryStockId = inv.Id AND d.ProductId = sp.ProductId
                          )
                    ),
                    SurplusCount = (
                        SELECT COUNT(*) FROM InventoryStockDetails d
                        WHERE d.InventoryStockId = inv.Id
                          AND NOT EXISTS (
                              SELECT 1 FROM InventoryStockProductSnapshots sp
                              WHERE sp.InventoryStockId = inv.Id AND sp.ProductId = d.ProductId
                          )
                    )
                FROM InventoryStocks inv
                WHERE inv.StockAtCount IS NULL
                   OR inv.FoundCount   IS NULL
                   OR inv.MissingCount IS NULL
                   OR inv.SurplusCount IS NULL;
                """
            );

            migrationBuilder.AlterColumn<int>(
                name: "SurplusCount",
                table: "InventoryStocks",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true
            );

            migrationBuilder.AlterColumn<int>(
                name: "StockAtCount",
                table: "InventoryStocks",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true
            );

            migrationBuilder.AlterColumn<int>(
                name: "MissingCount",
                table: "InventoryStocks",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true
            );

            migrationBuilder.AlterColumn<int>(
                name: "FoundCount",
                table: "InventoryStocks",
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
            migrationBuilder.AlterColumn<int>(
                name: "SurplusCount",
                table: "InventoryStocks",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int"
            );

            migrationBuilder.AlterColumn<int>(
                name: "StockAtCount",
                table: "InventoryStocks",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int"
            );

            migrationBuilder.AlterColumn<int>(
                name: "MissingCount",
                table: "InventoryStocks",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int"
            );

            migrationBuilder.AlterColumn<int>(
                name: "FoundCount",
                table: "InventoryStocks",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int"
            );
        }
    }
}
