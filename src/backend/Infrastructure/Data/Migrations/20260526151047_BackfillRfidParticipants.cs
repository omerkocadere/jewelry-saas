using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class BackfillRfidParticipants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Back-fill participant rows for existing RFID scans opened before
            // RFID_GetProductSnapshot was updated to write participant rows at scan-open.
            // Uses CreatedBy as the operator, Created as JoinedAt, TagsScanned as ScansCount,
            // and LastModified as LastScanAt (equals scan-close time for completed scans).
            // The NOT EXISTS guard makes the migration idempotent.
            migrationBuilder.Sql(
                """
                INSERT INTO dbo.InventoryStockParticipants
                    (InventoryStockId, UserId, JoinedAt, ScansCount, LastScanAt, TenantId)
                SELECT i.Id,
                       i.CreatedBy,
                       i.Created,
                       ISNULL(i.TagsScanned, 0),
                       CASE WHEN i.TagsScanned > 0 THEN i.LastModified ELSE NULL END,
                       i.TenantId
                FROM   dbo.InventoryStocks i
                WHERE  i.ScanType    = 1          -- InventoryScanType.Rfid
                  AND  i.CreatedBy   IS NOT NULL
                  AND  NOT EXISTS (
                           SELECT 1
                           FROM   dbo.InventoryStockParticipants p
                           WHERE  p.InventoryStockId = i.Id
                       );
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Remove back-filled rows. Any participant row on an RFID scan was created
            // by this migration — the old SP never wrote participants.
            migrationBuilder.Sql(
                """
                DELETE isp
                FROM   dbo.InventoryStockParticipants isp
                JOIN   dbo.InventoryStocks            i ON i.Id = isp.InventoryStockId
                WHERE  i.ScanType = 1;  -- InventoryScanType.Rfid
                """
            );
        }
    }
}
