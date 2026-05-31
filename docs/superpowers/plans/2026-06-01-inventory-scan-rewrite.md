# Inventory Scan Query Rewrite — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Eliminate the 3 OUTER APPLY correlated subqueries that fire once per page row in `GetInventoryScanProductsQuery` and the duplicate `InventoryStocks` round-trip in `GetQrScanLiveQuery`, by denormalising `ImageKey` onto the snapshot table and replacing the OUTER APPLYs with a single IN-subquery micro-batch.

**Architecture:** Add a nullable `ImageKey` column to `InventoryStockProductSnapshots` — populated at all 4 insertion points (1 raw-SQL C# command, 1 QR SP, 2 RFID SPs). The page query then reads `ImageKey` directly from the snapshot (no correlated subquery), while a single micro-batch JOIN fetches scan-meta for all page rows in one SQL statement. The live-scan handler merges its two `InventoryStocks` queries into one projection.

**Tech Stack:** EF Core 10, SQL Server, C# 14, .NET 10, MediatR, FluentValidation

---

## File Map

| File                                                                                                | Change                                                                          |
| --------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------- |
| `src/backend/Domain/InventoryStocks/InventoryStockProductSnapshot.cs`                               | Add `ImageKey` property                                                         |
| `src/backend/Infrastructure/Data/Configurations/InventoryStockProductSnapshotConfiguration.cs`      | Add `ImageKey` EF column config                                                 |
| EF migration (generated)                                                                            | Add nullable `ImageKey nvarchar(500)` column                                    |
| `src/backend/Application/InventoryStocks/StartQrScan/StartQrScanCommand.cs`                         | Add `ImageKey` to INSERT…SELECT (insertion point 1)                             |
| `src/backend/Infrastructure/Data/Scripts/QR_SPs.sql`                                                | Add `ImageKey` to Pass 2 Surplus INSERT (insertion point 2)                     |
| `src/backend/Infrastructure/Data/Scripts/RFID_SPs.sql`                                              | Add `ImageKey` to Stock INSERT + Surplus INSERT (insertion points 3 & 4)        |
| `src/backend/Application/InventoryStocks/GetInventoryScanProducts/GetInventoryScanProductsQuery.cs` | Full rewrite — 2 SQL queries (page + micro-batch) instead of 3-OUTER-APPLY page |
| `src/backend/Application/InventoryStocks/GetQrScanLive/GetQrScanLiveQuery.cs`                       | Merge Q1+Q2 into single projection                                              |

**Do NOT touch:**

- `GetInventoryScanReportQuery.cs` — already clean
- `GetInventoryStocksQuery.cs` — no snapshot JOINs
- `RegisterQrScanItemCommand.cs` — single-row lookups, EF change tracking needed
- `FilterFoundOrMissing()` method — already optimal (SQL IN subquery)

---

## Task 1: Add `ImageKey` to the domain entity

**Files:**

- Modify: `src/backend/Domain/InventoryStocks/InventoryStockProductSnapshot.cs`

- [ ] **Step 1: Add the property after `StateAtClose`**

Open `src/backend/Domain/InventoryStocks/InventoryStockProductSnapshot.cs`.
After the `StateAtClose` property (line 65), add:

```csharp
    /// <summary>
    /// ImageKey of the product's first display image at snapshot-write time.
    /// Populated by all four insertion paths so the report can show thumbnails without
    /// joining back to <c>ProductImages</c> on every page fetch.
    /// Null for historical rows created before this column was added.
    /// </summary>
    public string? ImageKey { get; set; }
```

---

## Task 2: Add EF Core column configuration for `ImageKey`

**Files:**

- Modify: `src/backend/Infrastructure/Data/Configurations/InventoryStockProductSnapshotConfiguration.cs`

- [ ] **Step 1: Add the property config before the index**

Open `src/backend/Infrastructure/Data/Configurations/InventoryStockProductSnapshotConfiguration.cs`.
After the `builder.Property(x => x.NetWeight).HasPrecision(9, 2);` line, add:

```csharp
        builder.Property(x => x.ImageKey).HasMaxLength(500).IsUnicode(false).IsRequired(false);
```

`IsUnicode(false)` maps to `varchar(500)` — image keys are ASCII S3/CloudFront paths.

---

## Task 3: Run the EF Core migration

- [ ] **Step 1: Run migration from repo root**

```powershell
cd c:\Users\zorka\Desktop\Store\Codes\Noktacode\KuyumSmart\KuyumSmart-Saas
dotnet ef migrations add AddImageKeyToInventoryStockProductSnapshot `
  --project src/backend/Infrastructure `
  --startup-project src/backend/Api `
  --output-dir Data/Migrations
```

Expected output ends with: `Done. To undo this action, use 'ef migrations remove'`

- [ ] **Step 2: Verify migration file content**

Open the generated migration file in `src/backend/Infrastructure/Data/Migrations/`. It should contain:

```csharp
migrationBuilder.AddColumn<string>(
    name: "ImageKey",
    table: "InventoryStockProductSnapshots",
    type: "varchar(500)",
    unicode: false,
    maxLength: 500,
    nullable: true);
```

If `type` is `nvarchar` instead of `varchar`, the configuration is wrong — fix `IsUnicode(false)` and regenerate.

---

## Task 4: Populate `ImageKey` — insertion point 1 of 4 (`StartQrScanCommand`)

**Files:**

- Modify: `src/backend/Application/InventoryStocks/StartQrScan/StartQrScanCommand.cs` (lines 62–80)

- [ ] **Step 1: Add `ImageKey` column and scalar subquery to the raw SQL INSERT**

Replace the `ExecuteSqlAsync` block (lines 62–80):

```csharp
// BEFORE
await dbContext.Database.ExecuteSqlAsync(
    $"""
    INSERT INTO InventoryStockProductSnapshots
        (InventoryStockId, ProductId, StoreId, StoreName, Kind,
         Code, CustomBarcode, ShortCode, CategoryId, CategoryName,
         MetalType, Purity, GrossWeight, NetWeight, State, StateAtClose)
    SELECT
        {scan.Id}, p.Id, p.StoreId, {store.Name}, {(int)SnapshotKind.Stock},
        p.Code, p.CustomBarcode, p.ShortCode, p.CategoryId, COALESCE(c.Name, ''),
        COALESCE(p.MetalType, 0), COALESCE(p.Purity, 0),
        p.GrossWeight, p.NetWeight, {(int)ProductState.Active}, NULL
    FROM Products p
    LEFT JOIN Categories c ON c.Id = p.CategoryId
    WHERE p.StoreId = {request.StoreId}
      AND p.State = {(int)ProductState.Active}
      AND p.IsDeleted = 0
    """,
    cancellationToken
);
```

Replace with:

```csharp
await dbContext.Database.ExecuteSqlAsync(
    $"""
    INSERT INTO InventoryStockProductSnapshots
        (InventoryStockId, ProductId, StoreId, StoreName, Kind,
         Code, CustomBarcode, ShortCode, CategoryId, CategoryName,
         MetalType, Purity, GrossWeight, NetWeight, State, StateAtClose, ImageKey)
    SELECT
        {scan.Id}, p.Id, p.StoreId, {store.Name}, {(int)SnapshotKind.Stock},
        p.Code, p.CustomBarcode, p.ShortCode, p.CategoryId, COALESCE(c.Name, ''),
        COALESCE(p.MetalType, 0), COALESCE(p.Purity, 0),
        p.GrossWeight, p.NetWeight, {(int)ProductState.Active}, NULL,
        (SELECT TOP 1 pi.[ImageKey] FROM [ProductImages] pi
         WHERE pi.[ProductId] = p.[Id]
         ORDER BY pi.[DisplayOrder])
    FROM Products p
    LEFT JOIN Categories c ON c.Id = p.CategoryId
    WHERE p.StoreId = {request.StoreId}
      AND p.State = {(int)ProductState.Active}
      AND p.IsDeleted = 0
    """,
    cancellationToken
);
```

---

## Task 5: Populate `ImageKey` — insertion point 2 of 4 (`QR_SPs.sql` Pass 2)

**Files:**

- Modify: `src/backend/Infrastructure/Data/Scripts/QR_SPs.sql` (lines 47–70, Pass 2 Surplus INSERT)

- [ ] **Step 1: Add `ImageKey` column and scalar subquery to the Surplus INSERT**

Find the Pass 2 INSERT block (starts at `-- Pass 2: Materialise Surplus snapshot rows`).

Replace:

```sql
    INSERT INTO dbo.InventoryStockProductSnapshots
        (InventoryStockId, ProductId, StoreId, StoreName, Kind,
         Code, CustomBarcode, ShortCode, CategoryId, CategoryName,
         MetalType, Purity, GrossWeight, NetWeight, State)
    SELECT DISTINCT
        @ScanId,
        p.Id, p.StoreId, ISNULL(s.Name, N''), 2,  -- Kind = 2 = SnapshotKind.Surplus
        p.Code, p.CustomBarcode, p.ShortCode,
        c.Id, ISNULL(c.Name, N''),
        ISNULL(p.MetalType, 0), ISNULL(p.Purity, 0),
        p.GrossWeight, p.NetWeight, p.State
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
```

Replace with:

```sql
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
        (SELECT TOP 1 pi.[ImageKey] FROM dbo.ProductImages pi
         WHERE pi.[ProductId] = p.[Id]
         ORDER BY pi.[DisplayOrder])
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
```

---

## Task 6: Populate `ImageKey` — insertion points 3 & 4 (`RFID_SPs.sql`)

**Files:**

- Modify: `src/backend/Infrastructure/Data/Scripts/RFID_SPs.sql`
  - Insertion point 3: `RFID_GetProductSnapshot` Stock INSERT (~line 107)
  - Insertion point 4: `RFID_InsInventoryStock` Surplus INSERT (~line 295)

> ⚠️ SP parameter signatures are device-defined — **only the internal INSERT bodies change**.

- [ ] **Step 1: Fix insertion point 3 — `RFID_GetProductSnapshot` Stock INSERT**

Find the block starting with:

```sql
    INSERT INTO dbo.InventoryStockProductSnapshots
        (InventoryStockId, ProductId, StoreId, StoreName, Kind,
         Code, CustomBarcode, ShortCode,
         CategoryId, CategoryName, MetalType, Purity, GrossWeight, NetWeight, State)
    SELECT
        @InventoryStockId,
        p.Id, @StoreId, s.Name, 1, /* SnapshotKind.Stock */
        p.Code, p.CustomBarcode, p.ShortCode,
        c.Id, c.Name,
        p.MetalType, p.Purity, p.GrossWeight, p.NetWeight, p.State
    FROM   dbo.Products   p
    JOIN   dbo.Categories c ON c.Id = p.CategoryId
    JOIN   dbo.Stores     s ON s.Id = @StoreId
    WHERE  p.TenantId  = @TenantId
      AND  p.StoreId   = @StoreId
      AND  p.IsDeleted = 0
      AND  p.State     = 1; -- only Active products count toward the in-stock baseline
```

Replace with:

```sql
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
        (SELECT TOP 1 pi.[ImageKey] FROM dbo.ProductImages pi
         WHERE pi.[ProductId] = p.[Id]
         ORDER BY pi.[DisplayOrder])
    FROM   dbo.Products   p
    JOIN   dbo.Categories c ON c.Id = p.CategoryId
    JOIN   dbo.Stores     s ON s.Id = @StoreId
    WHERE  p.TenantId  = @TenantId
      AND  p.StoreId   = @StoreId
      AND  p.IsDeleted = 0
      AND  p.State     = 1; -- only Active products count toward the in-stock baseline
```

- [ ] **Step 2: Fix insertion point 4 — `RFID_InsInventoryStock` Surplus INSERT**

Find the block starting with:

```sql
    INSERT INTO dbo.InventoryStockProductSnapshots
        (InventoryStockId, ProductId, StoreId, StoreName, Kind,
         Code, CustomBarcode, ShortCode,
         CategoryId, CategoryName, MetalType, Purity, GrossWeight, NetWeight, State)
    SELECT DISTINCT
        @id, p.Id, p.StoreId, ISNULL(s.Name, N''), 2, /* SnapshotKind.Surplus */
        p.Code, p.CustomBarcode, p.ShortCode,
        c.Id, c.Name,
        p.MetalType, p.Purity, p.GrossWeight, p.NetWeight, p.State
    FROM   dbo.InventoryStockDetails d
    JOIN   dbo.Products     p ON p.Id          = d.ProductId
                             AND p.TenantId    = @TenantId
    JOIN   dbo.Categories   c ON c.Id          = p.CategoryId
    LEFT JOIN dbo.Stores    s ON s.Id          = p.StoreId
                             AND s.TenantId    = @TenantId
                             AND s.IsDeleted   = 0
    WHERE  d.InventoryStockId = @id
      AND  NOT EXISTS (
               SELECT 1 FROM dbo.InventoryStockProductSnapshots x
               WHERE  x.InventoryStockId = @id AND x.ProductId = p.Id
           );
```

Replace with:

```sql
    INSERT INTO dbo.InventoryStockProductSnapshots
        (InventoryStockId, ProductId, StoreId, StoreName, Kind,
         Code, CustomBarcode, ShortCode,
         CategoryId, CategoryName, MetalType, Purity, GrossWeight, NetWeight, State, ImageKey)
    SELECT DISTINCT
        @id, p.Id, p.StoreId, ISNULL(s.Name, N''), 2, /* SnapshotKind.Surplus */
        p.Code, p.CustomBarcode, p.ShortCode,
        c.Id, c.Name,
        p.MetalType, p.Purity, p.GrossWeight, p.NetWeight, p.State,
        (SELECT TOP 1 pi.[ImageKey] FROM dbo.ProductImages pi
         WHERE pi.[ProductId] = p.[Id]
         ORDER BY pi.[DisplayOrder])
    FROM   dbo.InventoryStockDetails d
    JOIN   dbo.Products     p ON p.Id          = d.ProductId
                             AND p.TenantId    = @TenantId
    JOIN   dbo.Categories   c ON c.Id          = p.CategoryId
    LEFT JOIN dbo.Stores    s ON s.Id          = p.StoreId
                             AND s.TenantId    = @TenantId
                             AND s.IsDeleted   = 0
    WHERE  d.InventoryStockId = @id
      AND  NOT EXISTS (
               SELECT 1 FROM dbo.InventoryStockProductSnapshots x
               WHERE  x.InventoryStockId = @id AND x.ProductId = p.Id
           );
```

---

## Task 7: Rewrite `GetInventoryScanProductsQuery` — eliminate OUTER APPLYs

**Files:**

- Modify: `src/backend/Application/InventoryStocks/GetInventoryScanProducts/GetInventoryScanProductsQuery.cs`

**Before:** One page query with 3 correlated scalar subqueries → SQL Server produces 3 OUTER APPLYs × N rows = up to 60 extra seeks for a 20-row page.

**After:** Two SQL statements total:

1. `COUNT` — unchanged
2. Page fetch — reads only snapshot columns (no correlated subqueries); `ImageKey` is now a column
3. Micro-batch — one `InventoryStockDetails` + `Users` JOIN with `ProductId IN (...)` — single round-trip for all scan-meta

`FilterFoundOrMissing()` is **preserved verbatim** (lines 160–184 — already optimal).

- [ ] **Step 1: Replace the page fetch + DTO assembly (lines 82–158) with the new implementation**

Replace everything from `// Capture stockId as a local...` (line 82) through the final `return new PaginatedList...` (line 157) with:

```csharp
        var stockId = request.InventoryStockId;

        // Query 2 — page fetch: reads ImageKey directly from snapshot column (zero OUTER APPLYs).
        var rows = await query
            .Skip((request.PageNumberValue - 1) * request.PageSizeValue)
            .Take(request.PageSizeValue)
            .Select(s => new
            {
                s.ProductId,
                s.Code,
                s.ShortCode,
                s.CategoryName,
                s.MetalType,
                s.Purity,
                s.GrossWeight,
                s.NetWeight,
                s.StoreId,
                s.StoreName,
                s.State,
                s.ImageKey,
            })
            .ToListAsync(cancellationToken);

        // Query 3 — scan-meta micro-batch: one SQL IN-query for all page rows.
        // Replaces the two correlated OUTER APPLYs (ScannedAt + ScannedByUserName) that previously
        // fired once per row. EF translates productIds.Contains() to a single IN (...) predicate.
        var productIds = rows.Select(r => r.ProductId).ToArray();
        var scanMetaRaw = await (
            from d in dbContext.InventoryStockDetails
            where d.InventoryStockId == stockId && productIds.Contains(d.ProductId)
            join u in dbContext.Users on d.CreatedBy equals (int?)u.Id into ug
            from user in ug.DefaultIfEmpty()
            orderby d.Id   // ascending = first scan first; C# GroupBy preserves this order
            select new
            {
                d.ProductId,
                d.Created,
                FirstName = (string?)user.FirstName,
                LastName  = (string?)user.LastName,
                UserName  = (string?)user.UserName,
                Email     = (string?)user.Email,
            }
        ).ToListAsync(cancellationToken);

        // Compute display name in C# — EF cannot translate .Trim() or string-concat expressions.
        var scanMetaByProduct = scanMetaRaw
            .GroupBy(x => x.ProductId)
            .ToDictionary(g => g.Key, g =>
            {
                var first = g.First(); // first scan (lowest Id) for this product
                var fullName = $"{first.FirstName} {first.LastName}".Trim();
                return (
                    ScannedAt: first.Created,
                    DisplayName: fullName.Length > 0 ? fullName : first.UserName ?? first.Email
                );
            });

        var dtos = rows.Select(r =>
        {
            scanMetaByProduct.TryGetValue(r.ProductId, out var meta);
            return new InventoryProductDto
            {
                ProductId = r.ProductId,
                Code = r.Code,
                ShortCode = r.ShortCode,
                CategoryName = r.CategoryName,
                MetalType = r.MetalType,
                Purity = r.Purity,
                GrossWeight = r.GrossWeight,
                NetWeight = r.NetWeight,
                StoreId = r.StoreId,
                StoreName = r.StoreName,
                State = r.State,
                MainImageUrl = string.IsNullOrEmpty(r.ImageKey)
                    ? null
                    : cfSigningService.GetSignedImageUrls(r.ImageKey!).Small,
                ScannedAt = meta == default ? null : meta.ScannedAt,
                ScannedByUserName = meta == default ? null : meta.DisplayName,
            };
        });

        return new PaginatedList<InventoryProductDto>(
            dtos.ToList(),
            totalCount,
            request.PageNumberValue,
            request.PageSizeValue
        );
```

- [ ] **Step 2: Remove the now-unused `#pragma warning` suppressions**

The `#pragma warning disable S3358` / `#pragma warning restore S3358` pair around the old OUTER APPLY expression tree no longer exists. Verify the file compiles without them (they were only on lines 124–126 of the old code).

---

## Task 8: Merge Q1+Q2 in `GetQrScanLiveQuery`

**Files:**

- Modify: `src/backend/Application/InventoryStocks/GetQrScanLive/GetQrScanLiveQuery.cs`

**Before:** Q1 (lines 39–48) and Q2 (lines 54–62) both query `InventoryStocks` with the same `WHERE s.Id == request.InventoryStockId` filter — two round-trips for data that can be returned in one projection.

**After:** Single `Select` projects `StoreName`, `CreatedBy`, `Status`, `TotalProducts`, and `ScannedUniqueProducts` together. Q3 (participants) and Q4 (recentRaw) are unchanged.

- [ ] **Step 1: Replace Q1+Q2 with a merged query**

Replace the Q1 block (lines 38–62):

```csharp
        // 1. Header — confirms scan exists (and is in current tenant via global filter).
        var header = await dbContext
            .InventoryStocks.AsNoTracking()
            .Where(s => s.Id == request.InventoryStockId && s.ScanType == InventoryScanType.QrCode)
            .Select(s => new
            {
                s.StoreName,
                s.CreatedBy,
                s.Status,
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (header is null)
            return Result.Failure<QrScanLiveDto>(InventoryStockErrors.ScanNotFound(request.InventoryStockId));

        // 2. Counts in a single round-trip.
        var counts = await dbContext
            .InventoryStocks.AsNoTracking()
            .Where(s => s.Id == request.InventoryStockId)
            .Select(s => new
            {
                TotalProducts = s.ProductSnapshots.Count(ps => ps.Kind == SnapshotKind.Stock),
                ScannedUniqueProducts = s.Details.Select(d => d.ProductId).Distinct().Count(),
            })
            .FirstAsync(cancellationToken);
```

With the merged single query:

```csharp
        // Q1 — header + counts merged into a single projection (was two InventoryStocks queries).
        var header = await dbContext
            .InventoryStocks.AsNoTracking()
            .Where(s => s.Id == request.InventoryStockId && s.ScanType == InventoryScanType.QrCode)
            .Select(s => new
            {
                s.StoreName,
                s.CreatedBy,
                s.Status,
                TotalProducts         = s.ProductSnapshots.Count(ps => ps.Kind == SnapshotKind.Stock),
                ScannedUniqueProducts = s.Details.Select(d => d.ProductId).Distinct().Count(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (header is null)
            return Result.Failure<QrScanLiveDto>(InventoryStockErrors.ScanNotFound(request.InventoryStockId));
```

- [ ] **Step 2: Update the result assembly to use `header` directly**

The existing result assembly (lines 105–114) reads `counts.TotalProducts` and `counts.ScannedUniqueProducts`.

Replace:

```csharp
        return new QrScanLiveDto
        {
            StoreName = header.StoreName,
            CreatedByUserId = header.CreatedBy,
            Status = header.Status,
            TotalProducts = counts.TotalProducts,
            ScannedUniqueProducts = counts.ScannedUniqueProducts,
            Participants = participants,
            RecentItems = recentItems,
        };
```

With:

```csharp
        return new QrScanLiveDto
        {
            StoreName = header.StoreName,
            CreatedByUserId = header.CreatedBy,
            Status = header.Status,
            TotalProducts = header.TotalProducts,
            ScannedUniqueProducts = header.ScannedUniqueProducts,
            Participants = participants,
            RecentItems = recentItems,
        };
```

- [ ] **Step 3: Delete the old `counts` variable**

After the merge, the `var counts = ...` block (Q2) no longer exists. Verify there is no dangling `counts` reference in the file.

---

## Task 9: Verify the build

- [ ] **Step 1: Build the backend**

```powershell
cd c:\Users\zorka\Desktop\Store\Codes\Noktacode\KuyumSmart\KuyumSmart-Saas
dotnet build src/backend/Api/Api.csproj --no-incremental -warnaserror 2>&1 | Select-String -Pattern "error|warning|Build succeeded"
```

Expected: `Build succeeded` with 0 errors and 0 warnings.

- [ ] **Step 2: Confirm DTOs are unchanged (no NSwag regeneration needed)**

`InventoryProductDto` is unchanged — `MainImageUrl`, `ScannedAt`, `ScannedByUserName` were already present. `QrScanLiveDto` fields `TotalProducts`, `ScannedUniqueProducts` were already present. NSwag regeneration is **not required**.

If the build fails, common causes:

- `meta == default` value-tuple default check — if the compiler infers a nullable reference type, change `meta == default` to `meta.ScannedAt == default && meta.DisplayName == null`, or change the dictionary value type to a class/record.
- Missing `using` for `System.Diagnostics` (needed for `UnreachableException`) — already present in the file.

---

## Self-Review Checklist

| Requirement                                           | Covered by                         |
| ----------------------------------------------------- | ---------------------------------- |
| `ImageKey` on domain entity                           | Task 1                             |
| EF column config (`varchar(500)`, nullable)           | Task 2                             |
| EF migration                                          | Task 3                             |
| QR StartScan insertion point                          | Task 4                             |
| QR Finalize SP insertion point                        | Task 5                             |
| RFID Stock SP insertion point                         | Task 6 step 1                      |
| RFID Surplus SP insertion point                       | Task 6 step 2                      |
| Eliminate 3 OUTER APPLYs in page query                | Task 7                             |
| Micro-batch for scan-meta (single IN-query)           | Task 7                             |
| C#-side display-name computation (EF translation fix) | Task 7                             |
| `FilterFoundOrMissing` preserved verbatim             | Task 7 (no change)                 |
| Merge Q1+Q2 in GetQrScanLiveQuery                     | Task 8                             |
| Build passes with 0 errors/warnings                   | Task 9                             |
| No NSwag regeneration needed                          | Task 9 step 2                      |
| No commits by agent                                   | Throughout (user commits manually) |
| `RegisterQrScanItemCommand` untouched                 | Not in file map                    |
| `GetInventoryScanReportQuery` untouched               | Not in file map                    |
| `GetInventoryStocksQuery` untouched                   | Not in file map                    |
| RFID SP signatures unchanged                          | Task 6 (only INSERT body changes)  |
