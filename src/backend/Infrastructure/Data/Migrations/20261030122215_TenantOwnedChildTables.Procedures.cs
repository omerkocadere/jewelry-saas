namespace KuyumSmart.Infrastructure.Data.Migrations
{
    public partial class TenantOwnedChildTables
    {
        // Each procedure of Scripts/RFID_SPs.sql and Scripts/QR_SPs.sql as this migration deploys it: its batch from
        // CREATE OR ALTER PROCEDURE to its GO, verbatim. ProcedureScriptsTests holds the scripts equal to what the
        // migrations deploy; a change to a procedure is a migration of its own, which carries the new text.
        private static readonly string[] DeployedProcedures =
        [
            RfidGetUsers,
            RfidGetStores,
            RfidGetCategories,
            RfidGetGoldKarats,
            RfidGetProductSnapshot,
            RfidInsInventoryStock,
            QrFinalizeInventoryStock,
        ];

        // The three this migration changes, as they stood before it (545e8e0f), for the way back.
        private static readonly string[] ProceduresBefore =
        [
            RfidGetProductSnapshotBefore,
            RfidInsInventoryStockBefore,
            QrFinalizeInventoryStockBefore,
        ];

        private const string RfidGetUsers = """
            CREATE OR ALTER PROCEDURE [dbo].[RFID_GetUsers]
                @DeviceId VARCHAR(100) = 'topaloglu.c5.1',
                @TenantId INT          = 1
            AS
            BEGIN
                SET NOCOUNT ON;

                SELECT
                    Id,
                    UserName
                FROM AspNetUsers
                WHERE
                    TenantId  = @TenantId
                    AND IsDeleted = 0;
            END;
            """;

        private const string RfidGetStores = """
            CREATE OR ALTER PROCEDURE [dbo].[RFID_GetStores]
                @DeviceId VARCHAR(100) = 'topaloglu.c5.1',
                @TenantId INT          = 1
            AS
            BEGIN
                SET NOCOUNT ON;

                SELECT
                    Id,
                    Name
                FROM Stores
                WHERE
                    TenantId  = @TenantId
                    AND IsDeleted = 0;
            END;
            """;

        private const string RfidGetCategories = """
            CREATE OR ALTER PROCEDURE [dbo].[RFID_GetCategories]
                @DeviceId VARCHAR(100) = 'topaloglu.c5.1',
                @TenantId INT          = 1
            AS
            BEGIN
                SET NOCOUNT ON;

                SELECT
                    Id,
                    Name
                FROM Categories
                ORDER BY DisplayOrder, Code;
            END;
            """;

        private const string RfidGetGoldKarats = """
            CREATE OR ALTER PROCEDURE [dbo].[RFID_GetGoldKarats]
                @DeviceId VARCHAR(100) = 'topaloglu.c5.1',
                @TenantId INT          = 1
            AS
            BEGIN
                SET NOCOUNT ON;

                SELECT Id, Name
                FROM (VALUES (8, '8K'), (10, '10K'), (14, '14K'), (18, '18K'), (22, '22K'), (24, '24K')) AS k(Id, Name)
                ORDER BY Id;
            END;
            """;

        private const string RfidGetProductSnapshot = """
            CREATE OR ALTER PROCEDURE [dbo].[RFID_GetProductSnapshot]
                @DeviceId   VARCHAR(100)  = 'topaloglu.c5.1',
                @TenantId   INT           = 1,
                @StoreId    INT           = 1,
                @UserId     INT           = 1,
                @Notes      NVARCHAR(2000) = NULL,
                @CategoryId INT           = NULL,
                @Purity     INT           = NULL
            AS
            BEGIN
                SET NOCOUNT ON;
                SET XACT_ABORT ON;

                DECLARE @InventoryStockId INT;

                -- Guard: an explicit category scope must reference an existing category.
                -- Categories are a global catalog, so no tenant check applies. NULL = whole store.
                IF @CategoryId IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.Categories WHERE Id = @CategoryId)
                    THROW 50002, 'RFID_GetProductSnapshot: CategoryId does not exist.', 1;

                -- Guard: an explicit karat scope must be a gold karat (silver out of scope). NULL = all karats.
                -- Keep this gold-karat set in sync with RFID_GetGoldKarats (above) and KaratFineness.GoldKarats (C#).
                IF @Purity IS NOT NULL AND @Purity NOT IN (8, 10, 14, 18, 22, 24)
                    THROW 50003, 'RFID_GetProductSnapshot: Purity must be a gold karat.', 1;

                BEGIN TRANSACTION;

                -- 1. Create the scan session.
                --    StoreName is denormalized so reports survive a store rename or deletion.
                --    CategoryId/CategoryName/Purity are frozen when the scan is scoped (NULL = whole store / all karats).
                INSERT INTO dbo.InventoryStocks
                    (TenantId, StoreId, StoreName, CategoryId, CategoryName, Purity, Notes, ScanType, Created, CreatedBy)
                SELECT @TenantId, @StoreId, s.Name,
                       @CategoryId, (SELECT c.Name FROM dbo.Categories c WHERE c.Id = @CategoryId), @Purity,
                       @Notes, 1 /*Rfid*/, SYSDATETIMEOFFSET(), @UserId
                FROM   dbo.Stores s
                WHERE  s.Id = @StoreId AND s.TenantId = @TenantId AND s.IsDeleted = 0;

                SET @InventoryStockId = SCOPE_IDENTITY();

                -- Guard: no row means the store doesn't exist, belongs to another tenant, or is deleted.
                IF @InventoryStockId IS NULL
                    THROW 50001, 'RFID_GetProductSnapshot: StoreId does not belong to TenantId or store is deleted.', 1;

                -- 2. Snapshot every Active product (State = 1) currently in the store.
                --    All historical references — Tenant, Store, Category, Product attrs —
                --    are denormalized so reports remain accurate even if the source rows
                --    are later renamed, reassigned or deleted.
                --    Kind = 1 (Stock) marks rows produced at scan-open time. Surplus rows
                --    (Kind = 2) are inserted by RFID_InsInventoryStock at scan-close time.
                --
                --    KNOWN RACE CONDITION: there is no lock between scan-open and scan-close.
                --    If a product is moved into this store (or activated) AFTER this snapshot
                --    but BEFORE scan-close, its tag may be physically read and will appear as
                --    Surplus even though it is Active and now belongs to this store.
                --    The inverse is also true: a product moved OUT of the store after this
                --    snapshot but whose tag is still physically present will be counted as Found
                --    even though it is digitally in another store at scan-close time.
                --    Scan sessions are typically seconds-to-minutes, so this window is small
                --    and the impact is accepted as a known trade-off. See INVENTORY-SCAN.md.
                INSERT INTO dbo.InventoryStockProductSnapshots
                    (TenantId, InventoryStockId, ProductId, StoreId, StoreName, Kind,
                     Code, CustomBarcode, ShortCode,
                     CategoryId, CategoryName, MetalType, Purity, GrossWeight, NetWeight, State, ImageKey)
                SELECT
                    @TenantId, @InventoryStockId,
                    p.Id, @StoreId, s.Name, 1, /* SnapshotKind.Stock */
                    p.Code, p.CustomBarcode, p.ShortCode,
                    c.Id, c.Name,
                    p.MetalType, p.Purity, p.GrossWeight, p.NetWeight, p.State,
                    (SELECT TOP 1 pi.[ImageKey] FROM dbo.ProductImages pi WHERE pi.ProductId = p.Id ORDER BY pi.DisplayOrder)
                FROM   dbo.Products   p
                JOIN   dbo.Categories c ON c.Id = p.CategoryId
                JOIN   dbo.Stores     s ON s.Id = @StoreId
                WHERE  p.TenantId  = @TenantId
                  AND  p.StoreId   = @StoreId
                  AND  p.IsDeleted = 0
                  AND  p.State     = 1 -- only Active products count toward the in-stock baseline
                  AND  (@CategoryId IS NULL OR p.CategoryId = @CategoryId) -- optional category scope (mirrors QR)
                  AND  (@Purity IS NULL OR p.Purity = @Purity); -- optional gold-karat scope (mirrors QR)

                -- StockAtCount equals the number of rows just inserted — capture via @@ROWCOUNT.
                UPDATE dbo.InventoryStocks
                SET    StockAtCount = @@ROWCOUNT
                WHERE  Id = @InventoryStockId;

                -- Register the scan operator as a participant. Stats (ScansCount, LastScanAt) are
                -- back-filled by RFID_InsInventoryStock at scan-close once TagsScanned is known.
                INSERT INTO dbo.InventoryStockParticipants (TenantId, InventoryStockId, UserId, JoinedAt, ScansCount)
                VALUES (@TenantId, @InventoryStockId, @UserId, SYSDATETIMEOFFSET(), 0);

                COMMIT TRANSACTION;

                -- Result set 1: session id (device persists this for the follow-up SP call).
                SELECT @InventoryStockId AS Id;

                -- Result set 2: product list for the device to diff against scanned tags.
                --   The device maps these by COLUMN NAME, not by position, so column order here is free —
                --   but the names are a contract. Renaming one breaks the device silently (the field simply
                --   arrives empty); adding one is safe.
                --   IsInStock is always 1 here because the snapshot only contains Active products (filtered
                --   above); it is kept because the device-defined shape has always carried it.
                --   Every column is read straight off the snapshot row — these values were frozen at
                --   scan-open, so a later rename or edit cannot alter what the operator is counting.
                --   ShortCode addresses the product-photo endpoint
                --   (GET /api/Products/image/{shortCode}?size=medium); EPC identifies the tag. EPC is
                --   deliberately NOT the image key: it is deterministic and sequential, so an anonymous
                --   EPC-addressed endpoint would be trivially enumerable across tenants. ShortCode is
                --   nullable — a product without one returns NULL and the device shows a placeholder.
                SELECT Code,
                       ProductId,
                       EPC = CONCAT('4B535', FORMAT(@TenantId, 'd5'), FORMAT(0, 'd4'), FORMAT(ProductId, 'd10') ),
                       GrossWeight = ISNULL(GrossWeight, 0),
                       NetWeight = ISNULL(NetWeight, 0),
                       IsInStock = CAST(1 AS BIT),
                       ShortCode,
                       Purity,
                       CategoryName,
                       StoreName
                FROM   dbo.InventoryStockProductSnapshots
                WHERE  InventoryStockId = @InventoryStockId
                  AND  Kind = 1;
            END;
            """;

        private const string RfidInsInventoryStock = """
            CREATE OR ALTER PROCEDURE [dbo].[RFID_InsInventoryStock]
                @DeviceId  VARCHAR(100)   = 'topaloglu.c5.1',
                @id        INT,
                @tagsJson  NVARCHAR(MAX)  = NULL
            AS
            BEGIN
                SET NOCOUNT ON;
                SET XACT_ABORT ON;

                -- Reject NULL, empty string, and non-array JSON (e.g. 'null', '{}').
                -- The device is expected to send a JSON array: [{"Epc":"...","Count":N}, ...].
                -- Property names are case-sensitive in SQL Server JSON; the device MUST use
                -- PascalCase "Epc" and "Count" as defined in the RFID device contract.
                -- @DeviceId is reserved for future audit/logging and is currently unused.
                IF @tagsJson IS NULL OR LEN(@tagsJson) = 0 OR LEFT(LTRIM(@tagsJson), 1) <> '['
                    RETURN;

                BEGIN TRANSACTION;

                -- Lock the parent row for the duration of the transaction to prevent
                -- concurrent submissions from racing on statistics computation.
                DECLARE @TenantId INT, @StoreId INT, @StoreName NVARCHAR(200);
                SELECT @TenantId = TenantId, @StoreId = StoreId, @StoreName = StoreName
                FROM   dbo.InventoryStocks WITH (UPDLOCK, HOLDLOCK)
                WHERE  Id = @id;

                IF @TenantId IS NULL
                    THROW 50001, 'InventoryStock not found.', 1;

                -- Resolve the operator's UserId from the participant who opened the session.
                -- Used to populate CreatedBy on the scan detail rows for audit/reporting.
                DECLARE @OperatorUserId INT;
                SELECT @OperatorUserId = UserId
                FROM   dbo.InventoryStockParticipants
                WHERE  InventoryStockId = @id;

                -- 1. Parse the JSON tag list, deduplicate EPCs, and insert scan detail rows.
                --
                --    • CAST to VARCHAR(200) normalises the NVARCHAR returned by JSON_VALUE.
                --    • Property-name lookup is case-sensitive in SQL Server JSON, so we
                --      coalesce PascalCase 'Epc' (the contracted shape) with common variants
                --      ('epc', 'EPC') as defensive hardening against device firmware drift.
                --    • The inner GROUP BY collapses duplicate EPCs within a single JSON payload.
                --    • WHERE NOT EXISTS makes the INSERT idempotent: if the device retries,
                --      already-inserted tags are silently skipped; stats are recomputed below.
                --    • INNER JOIN decodes the EPC: ProductId = SUBSTRING(epc, 15, 10).
                --      Tags whose EPC cannot be resolved (wrong prefix, wrong tenant segment,
                --      or no matching product) are silently discarded — not inserted.
                --    • IsDeleted is intentionally NOT filtered here — a soft-deleted
                --      product whose physical tag is still scanned must still resolve to its
                --      ProductId so it nets out as Surplus.
                ;WITH RawTags AS (
                    SELECT
                        Epc = CAST(LTRIM(RTRIM(
                            COALESCE(JSON_VALUE([value], '$.Epc'),
                                     JSON_VALUE([value], '$.epc'),
                                     JSON_VALUE([value], '$.EPC'))
                        )) AS VARCHAR(200))
                    FROM OPENJSON(@tagsJson)
                    WHERE LTRIM(RTRIM(
                        COALESCE(JSON_VALUE([value], '$.Epc'),
                                 JSON_VALUE([value], '$.epc'),
                                 JSON_VALUE([value], '$.EPC'))
                    )) <> ''
                ),
                Tags AS (
                    -- DISTINCT: device contract guarantees no duplicate EPC rows (Count field is used instead),
                    -- but defensive deduplication guards against unexpected firmware behaviour.
                    SELECT DISTINCT Epc
                    FROM   RawTags
                )
                INSERT INTO dbo.InventoryStockDetails (TenantId, InventoryStockId, ProductId, EPC, Created, CreatedBy)
                SELECT
                    @TenantId, -- the count's own, read off its row above
                    @id,
                    p.Id,
                    t.Epc,
                    SYSDATETIMEOFFSET(),
                    @OperatorUserId
                FROM       Tags             t
                INNER JOIN dbo.Products     p ON LEN(t.Epc)                                 = 24
                                             AND LEFT(t.Epc, 5)                             = '4B535'
                                             AND TRY_CAST(SUBSTRING(t.Epc, 6,  5) AS INT)  = @TenantId
                                             AND TRY_CAST(SUBSTRING(t.Epc, 15, 10) AS INT) = p.Id
                                             AND p.TenantId  = @TenantId
                                             -- EPC layout: 4B535{TID:D5}0000{PID:D10} — ProductId at chars 15-24.
                                             -- INNER JOIN: unresolvable tags (wrong prefix, wrong tenant, no product match)
                                             -- are silently discarded. Soft-deleted products ARE resolvable here.
                -- Idempotency guard: if the device retries (e.g. network timeout after a successful commit),
                -- already-inserted EPCs are silently skipped so statistics are not double-counted.
                WHERE NOT EXISTS (
                    SELECT 1 FROM dbo.InventoryStockDetails x
                    WHERE  x.InventoryStockId = @id AND x.EPC = t.Epc
                );

                -- 2. Materialise Surplus snapshot rows (Kind = 2) for resolved scanned
                --    products that are NOT already present in the Stock snapshot.
                --
                --    These rows capture the product's *current* store/state at scan-close time,
                --    so the report can show "this surplus item is currently Sold and lives in
                --    store X" — even months later. The row is idempotent because the snapshot
                --    PK is (InventoryStockId, ProductId).
                --
                --    The Stores LEFT JOIN is scoped to @TenantId to ensure the store name lookup
                --    belongs to the same session.
                --    Soft-deleted products are intentionally allowed so stale physical tags can
                --    still surface as Surplus.
                INSERT INTO dbo.InventoryStockProductSnapshots
                    (TenantId, InventoryStockId, ProductId, StoreId, StoreName, Kind,
                     Code, CustomBarcode, ShortCode,
                     CategoryId, CategoryName, MetalType, Purity, GrossWeight, NetWeight, State, ImageKey)
                SELECT DISTINCT
                    @TenantId, @id, p.Id, p.StoreId, ISNULL(s.Name, N''), 2, /* SnapshotKind.Surplus */
                    p.Code, p.CustomBarcode, p.ShortCode,
                    c.Id, c.Name,
                    p.MetalType, p.Purity, p.GrossWeight, p.NetWeight, p.State,
                    (SELECT TOP 1 pi.[ImageKey] FROM dbo.ProductImages pi WHERE pi.ProductId = p.Id ORDER BY pi.DisplayOrder)
                FROM   dbo.InventoryStockDetails d
                JOIN   dbo.Products     p ON p.Id          = d.ProductId
                                         AND p.TenantId    = @TenantId
                JOIN   dbo.Categories   c ON c.Id          = p.CategoryId
                LEFT JOIN dbo.Stores    s ON s.Id          = p.StoreId
                                         AND s.TenantId    = @TenantId
                                         AND s.IsDeleted   = 0
                WHERE  d.InventoryStockId = @id
                  -- Skip products already in the snapshot (Kind = 1 Stock rows inserted at scan-open time).
                  -- Without this, a scanned Stock product would get a duplicate Kind = 2 Surplus row
                  -- and be counted as both Found and Surplus simultaneously.
                  AND  NOT EXISTS (
                           SELECT 1 FROM dbo.InventoryStockProductSnapshots x
                           WHERE  x.InventoryStockId = @id AND x.ProductId = p.Id
                       );

                -- 2.5. StateChanged restoration: capture the LIVE state of every Stock-snapshot
                --      product at scan-close time. Without this, a product that was sold or
                --      archived between scan-open and scan-close gets misclassified as Missing
                --      (its EPC isn't physically present because the item left the store).
                --
                --      ProductState values: 1 = Active, 2 = Archived, 3 = Deleted, 4 = Sold (matches the
                --      Domain enum). Soft-deleted products are treated as Deleted so their
                --      "absence" reads as StateChanged rather than Missing.
                UPDATE ips
                SET    ips.StateAtClose = p.State
                FROM   dbo.InventoryStockProductSnapshots ips
                JOIN   dbo.Products                       p ON p.Id = ips.ProductId
                WHERE  ips.InventoryStockId = @id
                  AND  ips.Kind             = 1  -- Stock only; Surplus rows already carry the live state in `State`
                  AND  p.IsDeleted          = 0;

                -- Catch products that were soft-deleted during the scan window: treat as Deleted (3)
                -- so they bucket into StateChanged, not Missing.
                UPDATE ips
                SET    ips.StateAtClose = 3  -- Deleted
                FROM   dbo.InventoryStockProductSnapshots ips
                WHERE  ips.InventoryStockId = @id
                  AND  ips.Kind             = 1
                  AND  ips.StateAtClose IS NULL;

                -- 3. Compute and persist all scan statistics in a single UPDATE.
                --    Two pre-aggregated CTEs replace five correlated subqueries.
                --    The snapshot CTE uses a LEFT JOIN to a per-product distinct-detail set
                --    so EXISTS-style logic stays inside the aggregate-friendly SUM(IIF(...)).
                --
                --    Post-StateChanged: Found and Missing are computed over ACTIVE Stock rows
                --    only (StateAtClose = 1 or NULL). Rows whose StateAtClose != 1 land in
                --    StateChangedCount instead.
                ;WITH DetailStats AS (
                    SELECT
                        TagsScanned = COUNT_BIG(*)
                    FROM dbo.InventoryStockDetails
                    WHERE InventoryStockId = @id
                ),
                DetailProducts AS (
                    SELECT DISTINCT ProductId
                    FROM   dbo.InventoryStockDetails
                    WHERE  InventoryStockId = @id
                ),
                SnapshotStats AS (
                    SELECT
                        -- Found / Missing: only rows that are STILL Active at scan-close.
                        FoundCount                   = SUM(CAST(IIF(s.Kind = 1
                                                                    AND (s.StateAtClose IS NULL OR s.StateAtClose = 1)
                                                                    AND dp.ProductId IS NOT NULL, 1, 0) AS BIGINT)),
                        MissingCount                 = SUM(CAST(IIF(s.Kind = 1
                                                                    AND (s.StateAtClose IS NULL OR s.StateAtClose = 1)
                                                                    AND dp.ProductId IS NULL,     1, 0) AS BIGINT)),
                        SurplusCount                 = SUM(CAST(IIF(s.Kind = 2,                              1, 0) AS BIGINT)),
                        -- StateChanged: Stock rows whose live state at scan-close is not Active.
                        StateChangedCount            = SUM(CAST(IIF(s.Kind = 1
                                                                    AND s.StateAtClose IS NOT NULL
                                                                    AND s.StateAtClose <> 1, 1, 0) AS BIGINT)),
                        StateChangedGrossWeightTotal = SUM(CAST(IIF(s.Kind = 1
                                                                    AND s.StateAtClose IS NOT NULL
                                                                    AND s.StateAtClose <> 1, ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 2))),
                        -- Gross weight totals — uses (IS NULL OR = 1) for active check because RFID has no Pass 1 guarantee.
                        StockGrossWeightTotal        = SUM(CAST(IIF(s.Kind = 1, ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 2))),
                        FoundGrossWeightTotal        = SUM(CAST(IIF(s.Kind = 1
                                                                    AND (s.StateAtClose IS NULL OR s.StateAtClose = 1)
                                                                    AND dp.ProductId IS NOT NULL, ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 2))),
                        MissingGrossWeightTotal      = SUM(CAST(IIF(s.Kind = 1
                                                                    AND (s.StateAtClose IS NULL OR s.StateAtClose = 1)
                                                                    AND dp.ProductId IS NULL,     ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 2))),
                        SurplusGrossWeightTotal      = SUM(CAST(IIF(s.Kind = 2, ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 2)))
                    FROM      dbo.InventoryStockProductSnapshots s
                    LEFT JOIN DetailProducts                     dp ON dp.ProductId = s.ProductId
                    WHERE     s.InventoryStockId = @id
                )
                UPDATE i
                SET    i.TagsScanned                  = ds.TagsScanned,
                       i.FoundCount                   = ISNULL(ss.FoundCount,                   0),
                       i.MissingCount                 = ISNULL(ss.MissingCount,                 0),
                       i.SurplusCount                 = ISNULL(ss.SurplusCount,                 0),
                       i.StateChangedCount            = ISNULL(ss.StateChangedCount,            0),
                       i.StateChangedGrossWeightTotal = ISNULL(ss.StateChangedGrossWeightTotal,  0),
                       i.StockGrossWeightTotal        = ISNULL(ss.StockGrossWeightTotal,         0),
                       i.FoundGrossWeightTotal        = ISNULL(ss.FoundGrossWeightTotal,         0),
                       i.MissingGrossWeightTotal      = ISNULL(ss.MissingGrossWeightTotal,       0),
                       i.SurplusGrossWeightTotal      = ISNULL(ss.SurplusGrossWeightTotal,       0),
                       -- Mark the scan as Closed (2) — RFID scans are complete at this point.
                       -- Aligns with QR Closed status so filters work uniformly across both scan types.
                       i.Status                      = 2,
                       -- Mirror the EF AuditableEntityInterceptor so a raw SP close still
                       -- updates the audit timestamp; LastModifiedBy is left untouched
                       -- since SPs run outside any user-claim context.
                       i.LastModified                = SYSDATETIMEOFFSET()
                FROM   dbo.InventoryStocks i
                CROSS APPLY DetailStats   ds
                CROSS APPLY SnapshotStats ss
                WHERE  i.Id = @id;

                -- Back-fill scan stats onto the operator participant row written at scan-open.
                -- TagsScanned is the physical RFID tag count; it maps to ScansCount semantics for RFID.
                -- The participant row was inserted by RFID_GetProductSnapshot with ScansCount = 0.
                UPDATE isp
                SET    isp.ScansCount = i.TagsScanned,
                       isp.LastScanAt = SYSDATETIMEOFFSET()
                FROM   dbo.InventoryStockParticipants isp
                JOIN   dbo.InventoryStocks            i ON i.Id = isp.InventoryStockId
                WHERE  isp.InventoryStockId = @id;

                COMMIT TRANSACTION;
            END;
            """;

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

        private const string RfidGetProductSnapshotBefore = """
            CREATE OR ALTER PROCEDURE [dbo].[RFID_GetProductSnapshot]
                @DeviceId   VARCHAR(100)  = 'topaloglu.c5.1',
                @TenantId   INT           = 1,
                @StoreId    INT           = 1,
                @UserId     INT           = 1,
                @Notes      NVARCHAR(2000) = NULL,
                @CategoryId INT           = NULL,
                @Purity     INT           = NULL
            AS
            BEGIN
                SET NOCOUNT ON;
                SET XACT_ABORT ON;

                DECLARE @InventoryStockId INT;

                -- Guard: an explicit category scope must reference an existing category.
                -- Categories are a global catalog, so no tenant check applies. NULL = whole store.
                IF @CategoryId IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.Categories WHERE Id = @CategoryId)
                    THROW 50002, 'RFID_GetProductSnapshot: CategoryId does not exist.', 1;

                -- Guard: an explicit karat scope must be a gold karat (silver out of scope). NULL = all karats.
                -- Keep this gold-karat set in sync with RFID_GetGoldKarats (above) and KaratFineness.GoldKarats (C#).
                IF @Purity IS NOT NULL AND @Purity NOT IN (8, 10, 14, 18, 22, 24)
                    THROW 50003, 'RFID_GetProductSnapshot: Purity must be a gold karat.', 1;

                BEGIN TRANSACTION;

                -- 1. Create the scan session.
                --    StoreName is denormalized so reports survive a store rename or deletion.
                --    CategoryId/CategoryName/Purity are frozen when the scan is scoped (NULL = whole store / all karats).
                INSERT INTO dbo.InventoryStocks
                    (TenantId, StoreId, StoreName, CategoryId, CategoryName, Purity, Notes, ScanType, Created, CreatedBy)
                SELECT @TenantId, @StoreId, s.Name,
                       @CategoryId, (SELECT c.Name FROM dbo.Categories c WHERE c.Id = @CategoryId), @Purity,
                       @Notes, 1 /*Rfid*/, SYSDATETIMEOFFSET(), @UserId
                FROM   dbo.Stores s
                WHERE  s.Id = @StoreId AND s.TenantId = @TenantId AND s.IsDeleted = 0;

                SET @InventoryStockId = SCOPE_IDENTITY();

                -- Guard: no row means the store doesn't exist, belongs to another tenant, or is deleted.
                IF @InventoryStockId IS NULL
                    THROW 50001, 'RFID_GetProductSnapshot: StoreId does not belong to TenantId or store is deleted.', 1;

                -- 2. Snapshot every Active product (State = 1) currently in the store.
                --    All historical references — Tenant, Store, Category, Product attrs —
                --    are denormalized so reports remain accurate even if the source rows
                --    are later renamed, reassigned or deleted.
                --    Kind = 1 (Stock) marks rows produced at scan-open time. Surplus rows
                --    (Kind = 2) are inserted by RFID_InsInventoryStock at scan-close time.
                --
                --    KNOWN RACE CONDITION: there is no lock between scan-open and scan-close.
                --    If a product is moved into this store (or activated) AFTER this snapshot
                --    but BEFORE scan-close, its tag may be physically read and will appear as
                --    Surplus even though it is Active and now belongs to this store.
                --    The inverse is also true: a product moved OUT of the store after this
                --    snapshot but whose tag is still physically present will be counted as Found
                --    even though it is digitally in another store at scan-close time.
                --    Scan sessions are typically seconds-to-minutes, so this window is small
                --    and the impact is accepted as a known trade-off. See INVENTORY-SCAN.md.
                INSERT INTO dbo.InventoryStockProductSnapshots
                    (InventoryStockId, ProductId, StoreId, StoreName, Kind,
                     Code, CustomBarcode, ShortCode,
                     CategoryId, CategoryName, MetalType, Purity, GrossWeight, NetWeight, State, ImageKey)
                SELECT
                    @InventoryStockId,
                    p.Id, @StoreId, s.Name, 1, /* SnapshotKind.Stock */
                    p.Code, p.CustomBarcode, p.ShortCode,
                    c.Id, c.Name,
                    p.MetalType, p.Purity, p.GrossWeight, p.NetWeight, p.State,
                    (SELECT TOP 1 pi.[ImageKey] FROM dbo.ProductImages pi WHERE pi.ProductId = p.Id ORDER BY pi.DisplayOrder)
                FROM   dbo.Products   p
                JOIN   dbo.Categories c ON c.Id = p.CategoryId
                JOIN   dbo.Stores     s ON s.Id = @StoreId
                WHERE  p.TenantId  = @TenantId
                  AND  p.StoreId   = @StoreId
                  AND  p.IsDeleted = 0
                  AND  p.State     = 1 -- only Active products count toward the in-stock baseline
                  AND  (@CategoryId IS NULL OR p.CategoryId = @CategoryId) -- optional category scope (mirrors QR)
                  AND  (@Purity IS NULL OR p.Purity = @Purity); -- optional gold-karat scope (mirrors QR)

                -- StockAtCount equals the number of rows just inserted — capture via @@ROWCOUNT.
                UPDATE dbo.InventoryStocks
                SET    StockAtCount = @@ROWCOUNT
                WHERE  Id = @InventoryStockId;

                -- Register the scan operator as a participant. Stats (ScansCount, LastScanAt) are
                -- back-filled by RFID_InsInventoryStock at scan-close once TagsScanned is known.
                INSERT INTO dbo.InventoryStockParticipants (InventoryStockId, UserId, JoinedAt, ScansCount)
                VALUES (@InventoryStockId, @UserId, SYSDATETIMEOFFSET(), 0);

                COMMIT TRANSACTION;

                -- Result set 1: session id (device persists this for the follow-up SP call).
                SELECT @InventoryStockId AS Id;

                -- Result set 2: product list for the device to diff against scanned tags.
                --   The device maps these by COLUMN NAME, not by position, so column order here is free —
                --   but the names are a contract. Renaming one breaks the device silently (the field simply
                --   arrives empty); adding one is safe.
                --   IsInStock is always 1 here because the snapshot only contains Active products (filtered
                --   above); it is kept because the device-defined shape has always carried it.
                --   Every column is read straight off the snapshot row — these values were frozen at
                --   scan-open, so a later rename or edit cannot alter what the operator is counting.
                --   ShortCode addresses the product-photo endpoint
                --   (GET /api/Products/image/{shortCode}?size=medium); EPC identifies the tag. EPC is
                --   deliberately NOT the image key: it is deterministic and sequential, so an anonymous
                --   EPC-addressed endpoint would be trivially enumerable across tenants. ShortCode is
                --   nullable — a product without one returns NULL and the device shows a placeholder.
                SELECT Code,
                       ProductId,
                       EPC = CONCAT('4B535', FORMAT(@TenantId, 'd5'), FORMAT(0, 'd4'), FORMAT(ProductId, 'd10') ),
                       GrossWeight = ISNULL(GrossWeight, 0),
                       NetWeight = ISNULL(NetWeight, 0),
                       IsInStock = CAST(1 AS BIT),
                       ShortCode,
                       Purity,
                       CategoryName,
                       StoreName
                FROM   dbo.InventoryStockProductSnapshots
                WHERE  InventoryStockId = @InventoryStockId
                  AND  Kind = 1;
            END;
            """;

        private const string RfidInsInventoryStockBefore = """
            CREATE OR ALTER PROCEDURE [dbo].[RFID_InsInventoryStock]
                @DeviceId  VARCHAR(100)   = 'topaloglu.c5.1',
                @id        INT,
                @tagsJson  NVARCHAR(MAX)  = NULL
            AS
            BEGIN
                SET NOCOUNT ON;
                SET XACT_ABORT ON;

                -- Reject NULL, empty string, and non-array JSON (e.g. 'null', '{}').
                -- The device is expected to send a JSON array: [{"Epc":"...","Count":N}, ...].
                -- Property names are case-sensitive in SQL Server JSON; the device MUST use
                -- PascalCase "Epc" and "Count" as defined in the RFID device contract.
                -- @DeviceId is reserved for future audit/logging and is currently unused.
                IF @tagsJson IS NULL OR LEN(@tagsJson) = 0 OR LEFT(LTRIM(@tagsJson), 1) <> '['
                    RETURN;

                BEGIN TRANSACTION;

                -- Lock the parent row for the duration of the transaction to prevent
                -- concurrent submissions from racing on statistics computation.
                DECLARE @TenantId INT, @StoreId INT, @StoreName NVARCHAR(200);
                SELECT @TenantId = TenantId, @StoreId = StoreId, @StoreName = StoreName
                FROM   dbo.InventoryStocks WITH (UPDLOCK, HOLDLOCK)
                WHERE  Id = @id;

                IF @TenantId IS NULL
                    THROW 50001, 'InventoryStock not found.', 1;

                -- Resolve the operator's UserId from the participant who opened the session.
                -- Used to populate CreatedBy on the scan detail rows for audit/reporting.
                DECLARE @OperatorUserId INT;
                SELECT @OperatorUserId = UserId
                FROM   dbo.InventoryStockParticipants
                WHERE  InventoryStockId = @id;

                -- 1. Parse the JSON tag list, deduplicate EPCs, and insert scan detail rows.
                --
                --    • CAST to VARCHAR(200) normalises the NVARCHAR returned by JSON_VALUE.
                --    • Property-name lookup is case-sensitive in SQL Server JSON, so we
                --      coalesce PascalCase 'Epc' (the contracted shape) with common variants
                --      ('epc', 'EPC') as defensive hardening against device firmware drift.
                --    • The inner GROUP BY collapses duplicate EPCs within a single JSON payload.
                --    • WHERE NOT EXISTS makes the INSERT idempotent: if the device retries,
                --      already-inserted tags are silently skipped; stats are recomputed below.
                --    • INNER JOIN decodes the EPC: ProductId = SUBSTRING(epc, 15, 10).
                --      Tags whose EPC cannot be resolved (wrong prefix, wrong tenant segment,
                --      or no matching product) are silently discarded — not inserted.
                --    • IsDeleted is intentionally NOT filtered here — a soft-deleted
                --      product whose physical tag is still scanned must still resolve to its
                --      ProductId so it nets out as Surplus.
                ;WITH RawTags AS (
                    SELECT
                        Epc = CAST(LTRIM(RTRIM(
                            COALESCE(JSON_VALUE([value], '$.Epc'),
                                     JSON_VALUE([value], '$.epc'),
                                     JSON_VALUE([value], '$.EPC'))
                        )) AS VARCHAR(200))
                    FROM OPENJSON(@tagsJson)
                    WHERE LTRIM(RTRIM(
                        COALESCE(JSON_VALUE([value], '$.Epc'),
                                 JSON_VALUE([value], '$.epc'),
                                 JSON_VALUE([value], '$.EPC'))
                    )) <> ''
                ),
                Tags AS (
                    -- DISTINCT: device contract guarantees no duplicate EPC rows (Count field is used instead),
                    -- but defensive deduplication guards against unexpected firmware behaviour.
                    SELECT DISTINCT Epc
                    FROM   RawTags
                )
                INSERT INTO dbo.InventoryStockDetails (InventoryStockId, ProductId, EPC, Created, CreatedBy)
                SELECT
                    @id,
                    p.Id,
                    t.Epc,
                    SYSDATETIMEOFFSET(),
                    @OperatorUserId
                FROM       Tags             t
                INNER JOIN dbo.Products     p ON LEN(t.Epc)                                 = 24
                                             AND LEFT(t.Epc, 5)                             = '4B535'
                                             AND TRY_CAST(SUBSTRING(t.Epc, 6,  5) AS INT)  = @TenantId
                                             AND TRY_CAST(SUBSTRING(t.Epc, 15, 10) AS INT) = p.Id
                                             AND p.TenantId  = @TenantId
                                             -- EPC layout: 4B535{TID:D5}0000{PID:D10} — ProductId at chars 15-24.
                                             -- INNER JOIN: unresolvable tags (wrong prefix, wrong tenant, no product match)
                                             -- are silently discarded. Soft-deleted products ARE resolvable here.
                -- Idempotency guard: if the device retries (e.g. network timeout after a successful commit),
                -- already-inserted EPCs are silently skipped so statistics are not double-counted.
                WHERE NOT EXISTS (
                    SELECT 1 FROM dbo.InventoryStockDetails x
                    WHERE  x.InventoryStockId = @id AND x.EPC = t.Epc
                );

                -- 2. Materialise Surplus snapshot rows (Kind = 2) for resolved scanned
                --    products that are NOT already present in the Stock snapshot.
                --
                --    These rows capture the product's *current* store/state at scan-close time,
                --    so the report can show "this surplus item is currently Sold and lives in
                --    store X" — even months later. The row is idempotent because the snapshot
                --    PK is (InventoryStockId, ProductId).
                --
                --    The Stores LEFT JOIN is scoped to @TenantId to ensure the store name lookup
                --    belongs to the same session.
                --    Soft-deleted products are intentionally allowed so stale physical tags can
                --    still surface as Surplus.
                INSERT INTO dbo.InventoryStockProductSnapshots
                    (InventoryStockId, ProductId, StoreId, StoreName, Kind,
                     Code, CustomBarcode, ShortCode,
                     CategoryId, CategoryName, MetalType, Purity, GrossWeight, NetWeight, State, ImageKey)
                SELECT DISTINCT
                    @id, p.Id, p.StoreId, ISNULL(s.Name, N''), 2, /* SnapshotKind.Surplus */
                    p.Code, p.CustomBarcode, p.ShortCode,
                    c.Id, c.Name,
                    p.MetalType, p.Purity, p.GrossWeight, p.NetWeight, p.State,
                    (SELECT TOP 1 pi.[ImageKey] FROM dbo.ProductImages pi WHERE pi.ProductId = p.Id ORDER BY pi.DisplayOrder)
                FROM   dbo.InventoryStockDetails d
                JOIN   dbo.Products     p ON p.Id          = d.ProductId
                                         AND p.TenantId    = @TenantId
                JOIN   dbo.Categories   c ON c.Id          = p.CategoryId
                LEFT JOIN dbo.Stores    s ON s.Id          = p.StoreId
                                         AND s.TenantId    = @TenantId
                                         AND s.IsDeleted   = 0
                WHERE  d.InventoryStockId = @id
                  -- Skip products already in the snapshot (Kind = 1 Stock rows inserted at scan-open time).
                  -- Without this, a scanned Stock product would get a duplicate Kind = 2 Surplus row
                  -- and be counted as both Found and Surplus simultaneously.
                  AND  NOT EXISTS (
                           SELECT 1 FROM dbo.InventoryStockProductSnapshots x
                           WHERE  x.InventoryStockId = @id AND x.ProductId = p.Id
                       );

                -- 2.5. StateChanged restoration: capture the LIVE state of every Stock-snapshot
                --      product at scan-close time. Without this, a product that was sold or
                --      archived between scan-open and scan-close gets misclassified as Missing
                --      (its EPC isn't physically present because the item left the store).
                --
                --      ProductState values: 1 = Active, 2 = Archived, 3 = Deleted, 4 = Sold (matches the
                --      Domain enum). Soft-deleted products are treated as Deleted so their
                --      "absence" reads as StateChanged rather than Missing.
                UPDATE ips
                SET    ips.StateAtClose = p.State
                FROM   dbo.InventoryStockProductSnapshots ips
                JOIN   dbo.Products                       p ON p.Id = ips.ProductId
                WHERE  ips.InventoryStockId = @id
                  AND  ips.Kind             = 1  -- Stock only; Surplus rows already carry the live state in `State`
                  AND  p.IsDeleted          = 0;

                -- Catch products that were soft-deleted during the scan window: treat as Deleted (3)
                -- so they bucket into StateChanged, not Missing.
                UPDATE ips
                SET    ips.StateAtClose = 3  -- Deleted
                FROM   dbo.InventoryStockProductSnapshots ips
                WHERE  ips.InventoryStockId = @id
                  AND  ips.Kind             = 1
                  AND  ips.StateAtClose IS NULL;

                -- 3. Compute and persist all scan statistics in a single UPDATE.
                --    Two pre-aggregated CTEs replace five correlated subqueries.
                --    The snapshot CTE uses a LEFT JOIN to a per-product distinct-detail set
                --    so EXISTS-style logic stays inside the aggregate-friendly SUM(IIF(...)).
                --
                --    Post-StateChanged: Found and Missing are computed over ACTIVE Stock rows
                --    only (StateAtClose = 1 or NULL). Rows whose StateAtClose != 1 land in
                --    StateChangedCount instead.
                ;WITH DetailStats AS (
                    SELECT
                        TagsScanned = COUNT_BIG(*)
                    FROM dbo.InventoryStockDetails
                    WHERE InventoryStockId = @id
                ),
                DetailProducts AS (
                    SELECT DISTINCT ProductId
                    FROM   dbo.InventoryStockDetails
                    WHERE  InventoryStockId = @id
                ),
                SnapshotStats AS (
                    SELECT
                        -- Found / Missing: only rows that are STILL Active at scan-close.
                        FoundCount                   = SUM(CAST(IIF(s.Kind = 1
                                                                    AND (s.StateAtClose IS NULL OR s.StateAtClose = 1)
                                                                    AND dp.ProductId IS NOT NULL, 1, 0) AS BIGINT)),
                        MissingCount                 = SUM(CAST(IIF(s.Kind = 1
                                                                    AND (s.StateAtClose IS NULL OR s.StateAtClose = 1)
                                                                    AND dp.ProductId IS NULL,     1, 0) AS BIGINT)),
                        SurplusCount                 = SUM(CAST(IIF(s.Kind = 2,                              1, 0) AS BIGINT)),
                        -- StateChanged: Stock rows whose live state at scan-close is not Active.
                        StateChangedCount            = SUM(CAST(IIF(s.Kind = 1
                                                                    AND s.StateAtClose IS NOT NULL
                                                                    AND s.StateAtClose <> 1, 1, 0) AS BIGINT)),
                        StateChangedGrossWeightTotal = SUM(CAST(IIF(s.Kind = 1
                                                                    AND s.StateAtClose IS NOT NULL
                                                                    AND s.StateAtClose <> 1, ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 2))),
                        -- Gross weight totals — uses (IS NULL OR = 1) for active check because RFID has no Pass 1 guarantee.
                        StockGrossWeightTotal        = SUM(CAST(IIF(s.Kind = 1, ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 2))),
                        FoundGrossWeightTotal        = SUM(CAST(IIF(s.Kind = 1
                                                                    AND (s.StateAtClose IS NULL OR s.StateAtClose = 1)
                                                                    AND dp.ProductId IS NOT NULL, ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 2))),
                        MissingGrossWeightTotal      = SUM(CAST(IIF(s.Kind = 1
                                                                    AND (s.StateAtClose IS NULL OR s.StateAtClose = 1)
                                                                    AND dp.ProductId IS NULL,     ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 2))),
                        SurplusGrossWeightTotal      = SUM(CAST(IIF(s.Kind = 2, ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 2)))
                    FROM      dbo.InventoryStockProductSnapshots s
                    LEFT JOIN DetailProducts                     dp ON dp.ProductId = s.ProductId
                    WHERE     s.InventoryStockId = @id
                )
                UPDATE i
                SET    i.TagsScanned                  = ds.TagsScanned,
                       i.FoundCount                   = ISNULL(ss.FoundCount,                   0),
                       i.MissingCount                 = ISNULL(ss.MissingCount,                 0),
                       i.SurplusCount                 = ISNULL(ss.SurplusCount,                 0),
                       i.StateChangedCount            = ISNULL(ss.StateChangedCount,            0),
                       i.StateChangedGrossWeightTotal = ISNULL(ss.StateChangedGrossWeightTotal,  0),
                       i.StockGrossWeightTotal        = ISNULL(ss.StockGrossWeightTotal,         0),
                       i.FoundGrossWeightTotal        = ISNULL(ss.FoundGrossWeightTotal,         0),
                       i.MissingGrossWeightTotal      = ISNULL(ss.MissingGrossWeightTotal,       0),
                       i.SurplusGrossWeightTotal      = ISNULL(ss.SurplusGrossWeightTotal,       0),
                       -- Mark the scan as Closed (2) — RFID scans are complete at this point.
                       -- Aligns with QR Closed status so filters work uniformly across both scan types.
                       i.Status                      = 2,
                       -- Mirror the EF AuditableEntityInterceptor so a raw SP close still
                       -- updates the audit timestamp; LastModifiedBy is left untouched
                       -- since SPs run outside any user-claim context.
                       i.LastModified                = SYSDATETIMEOFFSET()
                FROM   dbo.InventoryStocks i
                CROSS APPLY DetailStats   ds
                CROSS APPLY SnapshotStats ss
                WHERE  i.Id = @id;

                -- Back-fill scan stats onto the operator participant row written at scan-open.
                -- TagsScanned is the physical RFID tag count; it maps to ScansCount semantics for RFID.
                -- The participant row was inserted by RFID_GetProductSnapshot with ScansCount = 0.
                UPDATE isp
                SET    isp.ScansCount = i.TagsScanned,
                       isp.LastScanAt = SYSDATETIMEOFFSET()
                FROM   dbo.InventoryStockParticipants isp
                JOIN   dbo.InventoryStocks            i ON i.Id = isp.InventoryStockId
                WHERE  isp.InventoryStockId = @id;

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
                    (InventoryStockId, ProductId, StoreId, StoreName, Kind,
                     Code, CustomBarcode, ShortCode, CategoryId, CategoryName,
                     MetalType, Purity, GrossWeight, NetWeight, State, ImageKey)
                SELECT DISTINCT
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
