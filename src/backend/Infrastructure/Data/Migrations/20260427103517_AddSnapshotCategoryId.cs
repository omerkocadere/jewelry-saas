using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSnapshotCategoryId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CategoryId",
                table: "InventoryStockProductSnapshots",
                type: "int",
                nullable: false,
                defaultValue: 0
            );

            // Best-effort backfill from the live Products table.
            // Rows for hard-deleted products (none expected — soft-delete is enforced)
            // will retain CategoryId = 0 as a sentinel for "category unknown".
            migrationBuilder.Sql(
                """
                UPDATE snap
                SET    snap.CategoryId = p.CategoryId
                FROM   dbo.InventoryStockProductSnapshots snap
                JOIN   dbo.Products p ON p.Id = snap.ProductId;
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "CategoryId", table: "InventoryStockProductSnapshots");
        }
    }
}
