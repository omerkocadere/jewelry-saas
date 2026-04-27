using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddInventoryStockUnknownCount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Column was added manually to the database before this migration was generated.
            // Guard prevents failure when this migration runs against that existing database.
            migrationBuilder.Sql(
                """
                IF COL_LENGTH('dbo.InventoryStocks', 'UnknownCount') IS NULL
                    ALTER TABLE dbo.InventoryStocks ADD UnknownCount INT NULL;
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Symmetric guard: only drop if the column actually exists.
            migrationBuilder.Sql(
                """
                IF COL_LENGTH('dbo.InventoryStocks', 'UnknownCount') IS NOT NULL
                    ALTER TABLE dbo.InventoryStocks DROP COLUMN UnknownCount;
                """
            );
        }
    }
}
