using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class SetRfidStatusToClosed : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Back-fill: every RFID scan that was completed (has Details) but has no Status
            // is semantically Closed. The SP previously omitted the Status column; now it sets 2.
            migrationBuilder.Sql(
                """
                UPDATE dbo.InventoryStocks
                SET    Status = 2  -- InventoryStockStatus.Closed
                WHERE  ScanType = 1  -- InventoryScanType.Rfid
                  AND  Status   IS NULL;
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE dbo.InventoryStocks
                SET    Status = NULL
                WHERE  ScanType = 1
                  AND  Status   = 2;
                """
            );
        }
    }
}
