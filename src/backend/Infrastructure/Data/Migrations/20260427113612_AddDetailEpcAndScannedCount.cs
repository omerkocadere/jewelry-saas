using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDetailEpcAndScannedCount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ---------------------------------------------------------------
            // InventoryStocks: new ScannedCount column (not in DB yet)
            // ---------------------------------------------------------------
            migrationBuilder.AddColumn<int>(
                name: "ScannedCount",
                table: "InventoryStocks",
                type: "int",
                nullable: false,
                defaultValue: 0
            );

            // ---------------------------------------------------------------
            // InventoryStockDetails: EPC and ReadCount were added manually.
            // Use idempotent SQL to handle both "column exists" and "doesn't exist" cases.
            // ---------------------------------------------------------------
            migrationBuilder.Sql(
                """
                IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.InventoryStockDetails') AND name = 'EPC')
                    ALTER TABLE dbo.InventoryStockDetails ADD [EPC] varchar(200) NOT NULL DEFAULT '';
                ELSE
                BEGIN
                    UPDATE dbo.InventoryStockDetails SET [EPC] = '' WHERE [EPC] IS NULL;
                    ALTER TABLE dbo.InventoryStockDetails ALTER COLUMN [EPC] varchar(200) NOT NULL;
                END;
                """
            );

            migrationBuilder.Sql(
                """
                IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.InventoryStockDetails') AND name = 'ReadCount')
                    ALTER TABLE dbo.InventoryStockDetails ADD ReadCount int NOT NULL DEFAULT 1;
                ELSE
                BEGIN
                    UPDATE dbo.InventoryStockDetails SET ReadCount = 1 WHERE ReadCount IS NULL;
                    ALTER TABLE dbo.InventoryStockDetails ALTER COLUMN ReadCount int NOT NULL;
                END;
                """
            );

            // ---------------------------------------------------------------
            // ProductId: the DB already has it as nullable. AlterColumn is a
            // no-op at the SQL level but keeps EF's model state correct.
            // ---------------------------------------------------------------
            migrationBuilder.AlterColumn<int>(
                name: "ProductId",
                table: "InventoryStockDetails",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int"
            );

            // ---------------------------------------------------------------
            // Index changes: drop the old unique (InventoryStockId, ProductId)
            // and replace with:
            //   • unique on (InventoryStockId, EPC)   — natural device key
            //   • non-unique on (InventoryStockId, ProductId)  — statistics join
            // Use conditional SQL because the DB state is unknown at deploy time.
            // ---------------------------------------------------------------
            migrationBuilder.Sql(
                """
                IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_InventoryStockDetails_InventoryStockId_ProductId' AND object_id = OBJECT_ID('dbo.InventoryStockDetails'))
                    DROP INDEX [IX_InventoryStockDetails_InventoryStockId_ProductId] ON [dbo].[InventoryStockDetails];
                """
            );

            migrationBuilder.Sql(
                """
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_InventoryStockDetails_InventoryStockId_EPC' AND object_id = OBJECT_ID('dbo.InventoryStockDetails'))
                    CREATE UNIQUE INDEX [IX_InventoryStockDetails_InventoryStockId_EPC] ON [dbo].[InventoryStockDetails] ([InventoryStockId], [EPC]);
                """
            );

            migrationBuilder.Sql(
                """
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_InventoryStockDetails_InventoryStockId_ProductId' AND object_id = OBJECT_ID('dbo.InventoryStockDetails'))
                    CREATE INDEX [IX_InventoryStockDetails_InventoryStockId_ProductId] ON [dbo].[InventoryStockDetails] ([InventoryStockId], [ProductId]);
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_InventoryStockDetails_InventoryStockId_EPC",
                table: "InventoryStockDetails"
            );

            migrationBuilder.DropIndex(
                name: "IX_InventoryStockDetails_InventoryStockId_ProductId",
                table: "InventoryStockDetails"
            );

            migrationBuilder.DropColumn(name: "ScannedCount", table: "InventoryStocks");

            migrationBuilder.DropColumn(name: "EPC", table: "InventoryStockDetails");

            migrationBuilder.DropColumn(name: "ReadCount", table: "InventoryStockDetails");

            migrationBuilder.AlterColumn<int>(
                name: "ProductId",
                table: "InventoryStockDetails",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockDetails_InventoryStockId_ProductId",
                table: "InventoryStockDetails",
                columns: new[] { "InventoryStockId", "ProductId" },
                unique: true
            );
        }
    }
}
