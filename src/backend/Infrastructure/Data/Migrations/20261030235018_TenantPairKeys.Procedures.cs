namespace KuyumSmart.Infrastructure.Data.Migrations
{
    public partial class TenantPairKeys
    {
        // QR_FinalizeInventoryStock as this migration deploys it, its batch in Scripts/QR_SPs.sql from CREATE OR ALTER
        // PROCEDURE to its GO, verbatim: every statement of the close names the tenant it is handed. And as it stood
        // before (TenantOwnedChildTables), for the way back. ProcedureScriptsTests holds the script equal to it.
        private const string QrFinalizeInventoryStock = """
            CREATE OR ALTER PROCEDURE [dbo].[QR_FinalizeInventoryStock]
                @ScanId   INT,
                @TenantId INT,
                @UserId   INT
            AS
            BEGIN
                SET NOCOUNT ON;
                -- A failed statement rolls the whole close back: a Surplus row the key to the count refuses leaves the scan open,
                -- never closed with its Surplus bucket empty.
                SET XACT_ABORT ON;

                BEGIN TRANSACTION;

                -- Pass 1: Capture live state at scan-close for every Stock snapshot row.
                --   Single-statement LEFT JOIN + COALESCE replaces the two-step RFID approach:
                --     non-deleted  → p.State (Active / Archived / Sold)
                --     soft-deleted → COALESCE yields 3 (Deleted), buckets into StateChanged not Missing
                UPDATE ips
                SET    ips.StateAtClose = COALESCE(p.State, 3)  -- 3 = Deleted
                FROM   dbo.InventoryStockProductSnapshots ips
                LEFT JOIN dbo.Products p ON p.Id = ips.ProductId AND p.IsDeleted = 0
                WHERE  ips.InventoryStockId = @ScanId
                  AND  ips.TenantId         = @TenantId
                  AND  ips.Kind             = 1;  -- SnapshotKind.Stock

                -- Pass 2: Materialise Surplus snapshot rows for scanned products absent from
                --   the Stock baseline. Soft-deleted products are allowed so stale physical
                --   codes still surface as Surplus.
                INSERT INTO dbo.InventoryStockProductSnapshots
                    (TenantId, InventoryStockId, ProductId, StoreId, StoreName, Kind,
                     Code, CustomBarcode, ShortCode, CategoryId, CategoryName,
                     MetalType, Purity, GrossWeight, NetWeight, State, ImageKey)
                SELECT DISTINCT
                    @TenantId,
                    @ScanId,
                    p.Id, p.StoreId, ISNULL(s.Name, N''), 2,  -- Kind = 2 = SnapshotKind.Surplus
                    p.Code, p.CustomBarcode, p.ShortCode,
                    c.Id, ISNULL(c.Name, N''),
                    ISNULL(p.MetalType, 0), ISNULL(p.Purity, 0),
                    p.GrossWeight, p.NetWeight, p.State,
                    (SELECT TOP 1 pi.[ImageKey] FROM dbo.ProductImages pi WHERE pi.ProductId = p.Id ORDER BY pi.DisplayOrder)
                FROM   dbo.InventoryStockDetails  d
                JOIN   dbo.Products               p ON p.Id       = d.ProductId
                                                   AND p.TenantId = @TenantId
                JOIN   dbo.Categories             c ON c.Id       = p.CategoryId
                LEFT JOIN dbo.Stores              s ON s.Id       = p.StoreId
                                                   AND s.TenantId = @TenantId
                                                   AND s.IsDeleted = 0
                WHERE  d.InventoryStockId = @ScanId
                  AND  NOT EXISTS (
                           SELECT 1 FROM dbo.InventoryStockProductSnapshots x
                           WHERE  x.InventoryStockId = @ScanId
                             AND  x.ProductId        = p.Id
                       );

                -- Pass 3: Compute all statistics and close the scan in a single CTE-based UPDATE.
                --   StockAtCount = Stock rows still Active at scan-close (= FoundCount + MissingCount).
                --   StateChanged rows are excluded from StockAtCount — mirrors C# QR behaviour.
                ;WITH DetailProducts AS (
                    SELECT DISTINCT ProductId
                    FROM   dbo.InventoryStockDetails
                    WHERE  InventoryStockId = @ScanId
                ),
                Stats AS (
                    SELECT
                        StockAtCount                 = SUM(CAST(IIF(s.Kind = 1 AND s.StateAtClose = 1,                              1, 0) AS BIGINT)),
                        TagsScanned                  = (SELECT COUNT_BIG(*) FROM dbo.InventoryStockDetails WHERE InventoryStockId = @ScanId),
                        FoundCount                   = SUM(CAST(IIF(s.Kind = 1 AND s.StateAtClose = 1 AND dp.ProductId IS NOT NULL, 1, 0) AS BIGINT)),
                        MissingCount                 = SUM(CAST(IIF(s.Kind = 1 AND s.StateAtClose = 1 AND dp.ProductId IS NULL,     1, 0) AS BIGINT)),
                        SurplusCount                 = SUM(CAST(IIF(s.Kind = 2,                                                     1, 0) AS BIGINT)),
                        StateChangedCount            = SUM(CAST(IIF(s.Kind = 1 AND s.StateAtClose <> 1,                             1, 0) AS BIGINT)),
                        StateChangedGrossWeightTotal = SUM(CAST(IIF(s.Kind = 1 AND s.StateAtClose <> 1,                ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 2))),
                        StockGrossWeightTotal        = SUM(CAST(IIF(s.Kind = 1,                                        ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 2))),
                        FoundGrossWeightTotal        = SUM(CAST(IIF(s.Kind = 1 AND s.StateAtClose = 1 AND dp.ProductId IS NOT NULL, ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 2))),
                        MissingGrossWeightTotal      = SUM(CAST(IIF(s.Kind = 1 AND s.StateAtClose = 1 AND dp.ProductId IS NULL,     ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 2))),
                        SurplusGrossWeightTotal      = SUM(CAST(IIF(s.Kind = 2,                                        ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 2)))
                    FROM      dbo.InventoryStockProductSnapshots s
                    LEFT JOIN DetailProducts                     dp ON dp.ProductId = s.ProductId
                    WHERE     s.InventoryStockId = @ScanId
                )
                UPDATE i
                SET    i.StockAtCount                 = ISNULL(ss.StockAtCount,                 0),
                       i.TagsScanned                  = ISNULL(ss.TagsScanned,                  0),
                       i.FoundCount                   = ISNULL(ss.FoundCount,                   0),
                       i.MissingCount                 = ISNULL(ss.MissingCount,                 0),
                       i.SurplusCount                 = ISNULL(ss.SurplusCount,                 0),
                       i.StateChangedCount            = ISNULL(ss.StateChangedCount,            0),
                       i.StateChangedGrossWeightTotal = ISNULL(ss.StateChangedGrossWeightTotal, 0),
                       i.StockGrossWeightTotal        = ISNULL(ss.StockGrossWeightTotal,        0),
                       i.FoundGrossWeightTotal        = ISNULL(ss.FoundGrossWeightTotal,        0),
                       i.MissingGrossWeightTotal      = ISNULL(ss.MissingGrossWeightTotal,      0),
                       i.SurplusGrossWeightTotal      = ISNULL(ss.SurplusGrossWeightTotal,      0),
                       i.Status                       = 2,              -- InventoryStockStatus.Closed
                       i.ClosedAt                     = GETUTCDATE(),
                       i.LastModified                 = SYSDATETIMEOFFSET(),
                       i.LastModifiedBy               = @UserId
                FROM   dbo.InventoryStocks i
                CROSS APPLY Stats ss
                WHERE  i.Id       = @ScanId
                  AND  i.TenantId = @TenantId;  -- closed only under its own tenant

                COMMIT TRANSACTION;
            END;
            """;

        private const string QrFinalizeInventoryStockBefore = """
            CREATE OR ALTER PROCEDURE [dbo].[QR_FinalizeInventoryStock]
                @ScanId   INT,
                @TenantId INT,
                @UserId   INT
            AS
            BEGIN
                SET NOCOUNT ON;
                -- A failed statement rolls the whole close back: a Surplus row the key to the count refuses leaves the scan open,
                -- never closed with its Surplus bucket empty.
                SET XACT_ABORT ON;

                BEGIN TRANSACTION;

                -- Pass 1: Capture live state at scan-close for every Stock snapshot row.
                --   Single-statement LEFT JOIN + COALESCE replaces the two-step RFID approach:
                --     non-deleted  → p.State (Active / Archived / Sold)
                --     soft-deleted → COALESCE yields 3 (Deleted), buckets into StateChanged not Missing
                UPDATE ips
                SET    ips.StateAtClose = COALESCE(p.State, 3)  -- 3 = Deleted
                FROM   dbo.InventoryStockProductSnapshots ips
                LEFT JOIN dbo.Products p ON p.Id = ips.ProductId AND p.IsDeleted = 0
                WHERE  ips.InventoryStockId = @ScanId
                  AND  ips.Kind             = 1;  -- SnapshotKind.Stock

                -- Pass 2: Materialise Surplus snapshot rows for scanned products absent from
                --   the Stock baseline. Soft-deleted products are allowed so stale physical
                --   codes still surface as Surplus.
                INSERT INTO dbo.InventoryStockProductSnapshots
                    (TenantId, InventoryStockId, ProductId, StoreId, StoreName, Kind,
                     Code, CustomBarcode, ShortCode, CategoryId, CategoryName,
                     MetalType, Purity, GrossWeight, NetWeight, State, ImageKey)
                SELECT DISTINCT
                    @TenantId,
                    @ScanId,
                    p.Id, p.StoreId, ISNULL(s.Name, N''), 2,  -- Kind = 2 = SnapshotKind.Surplus
                    p.Code, p.CustomBarcode, p.ShortCode,
                    c.Id, ISNULL(c.Name, N''),
                    ISNULL(p.MetalType, 0), ISNULL(p.Purity, 0),
                    p.GrossWeight, p.NetWeight, p.State,
                    (SELECT TOP 1 pi.[ImageKey] FROM dbo.ProductImages pi WHERE pi.ProductId = p.Id ORDER BY pi.DisplayOrder)
                FROM   dbo.InventoryStockDetails  d
                JOIN   dbo.Products               p ON p.Id       = d.ProductId
                                                   AND p.TenantId = @TenantId
                JOIN   dbo.Categories             c ON c.Id       = p.CategoryId
                LEFT JOIN dbo.Stores              s ON s.Id       = p.StoreId
                                                   AND s.TenantId = @TenantId
                                                   AND s.IsDeleted = 0
                WHERE  d.InventoryStockId = @ScanId
                  AND  NOT EXISTS (
                           SELECT 1 FROM dbo.InventoryStockProductSnapshots x
                           WHERE  x.InventoryStockId = @ScanId
                             AND  x.ProductId        = p.Id
                       );

                -- Pass 3: Compute all statistics and close the scan in a single CTE-based UPDATE.
                --   StockAtCount = Stock rows still Active at scan-close (= FoundCount + MissingCount).
                --   StateChanged rows are excluded from StockAtCount — mirrors C# QR behaviour.
                ;WITH DetailProducts AS (
                    SELECT DISTINCT ProductId
                    FROM   dbo.InventoryStockDetails
                    WHERE  InventoryStockId = @ScanId
                ),
                Stats AS (
                    SELECT
                        StockAtCount                 = SUM(CAST(IIF(s.Kind = 1 AND s.StateAtClose = 1,                              1, 0) AS BIGINT)),
                        TagsScanned                  = (SELECT COUNT_BIG(*) FROM dbo.InventoryStockDetails WHERE InventoryStockId = @ScanId),
                        FoundCount                   = SUM(CAST(IIF(s.Kind = 1 AND s.StateAtClose = 1 AND dp.ProductId IS NOT NULL, 1, 0) AS BIGINT)),
                        MissingCount                 = SUM(CAST(IIF(s.Kind = 1 AND s.StateAtClose = 1 AND dp.ProductId IS NULL,     1, 0) AS BIGINT)),
                        SurplusCount                 = SUM(CAST(IIF(s.Kind = 2,                                                     1, 0) AS BIGINT)),
                        StateChangedCount            = SUM(CAST(IIF(s.Kind = 1 AND s.StateAtClose <> 1,                             1, 0) AS BIGINT)),
                        StateChangedGrossWeightTotal = SUM(CAST(IIF(s.Kind = 1 AND s.StateAtClose <> 1,                ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 2))),
                        StockGrossWeightTotal        = SUM(CAST(IIF(s.Kind = 1,                                        ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 2))),
                        FoundGrossWeightTotal        = SUM(CAST(IIF(s.Kind = 1 AND s.StateAtClose = 1 AND dp.ProductId IS NOT NULL, ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 2))),
                        MissingGrossWeightTotal      = SUM(CAST(IIF(s.Kind = 1 AND s.StateAtClose = 1 AND dp.ProductId IS NULL,     ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 2))),
                        SurplusGrossWeightTotal      = SUM(CAST(IIF(s.Kind = 2,                                        ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 2)))
                    FROM      dbo.InventoryStockProductSnapshots s
                    LEFT JOIN DetailProducts                     dp ON dp.ProductId = s.ProductId
                    WHERE     s.InventoryStockId = @ScanId
                )
                UPDATE i
                SET    i.StockAtCount                 = ISNULL(ss.StockAtCount,                 0),
                       i.TagsScanned                  = ISNULL(ss.TagsScanned,                  0),
                       i.FoundCount                   = ISNULL(ss.FoundCount,                   0),
                       i.MissingCount                 = ISNULL(ss.MissingCount,                 0),
                       i.SurplusCount                 = ISNULL(ss.SurplusCount,                 0),
                       i.StateChangedCount            = ISNULL(ss.StateChangedCount,            0),
                       i.StateChangedGrossWeightTotal = ISNULL(ss.StateChangedGrossWeightTotal, 0),
                       i.StockGrossWeightTotal        = ISNULL(ss.StockGrossWeightTotal,        0),
                       i.FoundGrossWeightTotal        = ISNULL(ss.FoundGrossWeightTotal,        0),
                       i.MissingGrossWeightTotal      = ISNULL(ss.MissingGrossWeightTotal,      0),
                       i.SurplusGrossWeightTotal      = ISNULL(ss.SurplusGrossWeightTotal,      0),
                       i.Status                       = 2,              -- InventoryStockStatus.Closed
                       i.ClosedAt                     = GETUTCDATE(),
                       i.LastModified                 = SYSDATETIMEOFFSET(),
                       i.LastModifiedBy               = @UserId
                FROM   dbo.InventoryStocks i
                CROSS APPLY Stats ss
                WHERE  i.Id = @ScanId;

                COMMIT TRANSACTION;
            END;
            """;
    }
}
