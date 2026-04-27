using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RefactorInventoryScanFlow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_InventoryStocks_Tenants_TenantId",
                table: "InventoryStocks");

            migrationBuilder.DropColumn(
                name: "ReadCount",
                table: "InventoryStockDetails");

            migrationBuilder.RenameColumn(
                name: "UnknownCount",
                table: "InventoryStocks",
                newName: "UnknownTags");

            migrationBuilder.RenameColumn(
                name: "ScannedCount",
                table: "InventoryStocks",
                newName: "TagsScanned");

            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "InventoryStockProductSnapshots",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "StoreId",
                table: "InventoryStockProductSnapshots",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "StoreName",
                table: "InventoryStockProductSnapshots",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "TenantId",
                table: "InventoryStockProductSnapshots",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "TenantId",
                table: "InventoryStockDetails",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockProductSnapshots_InventoryStockId_Kind",
                table: "InventoryStockProductSnapshots",
                columns: new[] { "InventoryStockId", "Kind" });

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockProductSnapshots_TenantId",
                table: "InventoryStockProductSnapshots",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockDetails_TenantId",
                table: "InventoryStockDetails",
                column: "TenantId");

            // Backfill the new tenant-scope columns on detail + snapshot tables from the parent
            // InventoryStocks row so existing scan sessions remain queryable under the global
            // tenant filter. Snapshot rows produced by the old flow are all Stock-kind (Kind = 1).
            migrationBuilder.Sql(@"
                UPDATE d
                SET    d.TenantId = i.TenantId
                FROM   dbo.InventoryStockDetails d
                JOIN   dbo.InventoryStocks       i ON i.Id = d.InventoryStockId;

                UPDATE s
                SET    s.TenantId  = i.TenantId,
                       s.StoreId   = i.StoreId,
                       s.StoreName = i.StoreName,
                       s.Kind      = 1 -- SnapshotKind.Stock
                FROM   dbo.InventoryStockProductSnapshots s
                JOIN   dbo.InventoryStocks                i ON i.Id = s.InventoryStockId;
            ");

            // The temporary defaultValue on the new NOT NULL columns was only required so
            // EF could add them onto pre-existing rows. After backfill, drop the lingering
            // DEFAULT constraints so any future manual INSERT that omits a tenant scope or
            // snapshot kind fails loudly instead of silently writing TenantId=0 / Kind=0
            // rows that would slip past the global tenant filter and the report buckets.
            migrationBuilder.Sql(@"
                DECLARE @sql NVARCHAR(MAX) = N'';
                SELECT @sql = @sql + 'ALTER TABLE ' + QUOTENAME(OBJECT_SCHEMA_NAME(dc.parent_object_id))
                                   + '.'            + QUOTENAME(OBJECT_NAME(dc.parent_object_id))
                                   + ' DROP CONSTRAINT ' + QUOTENAME(dc.name) + ';'
                FROM   sys.default_constraints dc
                JOIN   sys.columns c ON c.object_id = dc.parent_object_id AND c.column_id = dc.parent_column_id
                WHERE  (OBJECT_NAME(dc.parent_object_id) = 'InventoryStockProductSnapshots'
                        AND c.name IN ('Kind','StoreId','StoreName','TenantId'))
                   OR  (OBJECT_NAME(dc.parent_object_id) = 'InventoryStockDetails'
                        AND c.name = 'TenantId');
                IF @sql <> '' EXEC sp_executesql @sql;
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_InventoryStockProductSnapshots_InventoryStockId_Kind",
                table: "InventoryStockProductSnapshots");

            migrationBuilder.DropIndex(
                name: "IX_InventoryStockProductSnapshots_TenantId",
                table: "InventoryStockProductSnapshots");

            migrationBuilder.DropIndex(
                name: "IX_InventoryStockDetails_TenantId",
                table: "InventoryStockDetails");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "InventoryStockProductSnapshots");

            migrationBuilder.DropColumn(
                name: "StoreId",
                table: "InventoryStockProductSnapshots");

            migrationBuilder.DropColumn(
                name: "StoreName",
                table: "InventoryStockProductSnapshots");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "InventoryStockProductSnapshots");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "InventoryStockDetails");

            migrationBuilder.RenameColumn(
                name: "UnknownTags",
                table: "InventoryStocks",
                newName: "UnknownCount");

            migrationBuilder.RenameColumn(
                name: "TagsScanned",
                table: "InventoryStocks",
                newName: "ScannedCount");

            migrationBuilder.AddColumn<int>(
                name: "ReadCount",
                table: "InventoryStockDetails",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryStocks_Tenants_TenantId",
                table: "InventoryStocks",
                column: "TenantId",
                principalTable: "Tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
