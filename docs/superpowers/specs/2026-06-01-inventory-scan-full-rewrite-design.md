# Inventory Scan System — Full Rewrite Design

**Date:** 2026-06-01  
**Branch:** `feature/qr-inventory-scan-and-statechanged`  
**Status:** Approved — ready for implementation planning

---

## Problem Statement

The inventory-scan query layer has accumulated three concrete performance issues:

| Pain Point                                   | File                                                  | Current Cost                                                                                                                                  |
| -------------------------------------------- | ----------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------- |
| 3 OUTER APPLYs per page row                  | `GetInventoryScanProductsQuery.cs` L106-127           | For a 20-row page: 60 correlated subqueries. One reaches back to `Products.WithDeleted()` + `ProductImages`, two hit `InventoryStockDetails`. |
| 4 DB round trips for the live-scan dashboard | `GetQrScanLiveQuery.cs`                               | Q1 and Q2 are separate queries on the same `InventoryStocks` row.                                                                             |
| `ImageKey` missing from all snapshot INSERTs | `StartQrScanCommand.cs`, `QR_SPs.sql`, `RFID_SPs.sql` | Reports and live views cannot read image from snapshot; they fall back to cross-table lookups at read time.                                   |

---

## Approved Approach: ImageKey-Only Denormalization

Add a single nullable `ImageKey` column to `InventoryStockProductSnapshot`. This one schema change:

1. Eliminates the `ImageKey` OUTER APPLY in the page query (join to `Products.WithDeleted() → ProductImages`).
2. Unlocks the `ScannedAt` / `ScannedByUserName` OUTER APPLY removal — they can move to a single micro-batch after the page is fetched.
3. Makes `InventoryStockProductSnapshot` truly self-contained for all read paths.

**Why not denormalize more fields?** All other product attributes (`Code`, `CategoryName`, `GrossWeight`, etc.) are already on the snapshot. `ImageKey` is the only missing field. Full denormalization of scanner metadata (`ScannedAt`, `ScannedByUserName`) is read-time — it belongs to `InventoryStockDetails`, not the snapshot.

---

## 1. Schema Change

### 1a. Domain Entity

File: `src/backend/Domain/InventoryStocks/InventoryStockProductSnapshot.cs`

```csharp
public string? ImageKey { get; set; }
```

### 1b. EF Configuration

File: `src/backend/Infrastructure/Data/Configurations/InventoryStockProductSnapshotConfiguration.cs`

```csharp
builder.Property(s => s.ImageKey)
    .HasMaxLength(500)
    .IsUnicode(false)
    .IsRequired(false);
```

### 1c. Migration

Run from repo root:

```bash
dotnet ef migrations add AddImageKeyToInventoryStockProductSnapshot \
  --project src/backend/Infrastructure \
  --startup-project src/backend/Api \
  --output-dir Data/Migrations
```

**Existing rows:** Historical snapshot rows will have `NULL ImageKey`. This is acceptable — old scan reports will show no image thumbnail. All new scans populate it from creation.

---

## 2. ImageKey Population — 4 Insertion Points

Every code path that inserts into `InventoryStockProductSnapshots` must include `ImageKey`.  
The scalar subquery pattern is identical everywhere:

```sql
(SELECT TOP 1 [ImageKey] FROM [dbo].[ProductImages] WHERE [ProductId] = p.Id ORDER BY [DisplayOrder])
```

### 2a. `StartQrScanCommand.cs` — Raw SQL Stock INSERT

File: `src/backend/Application/InventoryStocks/StartQrScan/StartQrScanCommand.cs`

Add `ImageKey` to the INSERT column list and the corresponding scalar subquery in the SELECT.

**Before column list:**

```
(InventoryStockId, ProductId, StoreId, StoreName, Kind,
 Code, CustomBarcode, ShortCode, CategoryId, CategoryName,
 MetalType, Purity, GrossWeight, NetWeight, State, StateAtClose)
```

**After column list:**

```
(InventoryStockId, ProductId, StoreId, StoreName, Kind,
 Code, CustomBarcode, ShortCode, CategoryId, CategoryName,
 MetalType, Purity, GrossWeight, NetWeight, State, StateAtClose, ImageKey)
```

**After SELECT — add as last column:**

```sql
(SELECT TOP 1 pi.[ImageKey]
 FROM [ProductImages] pi
 WHERE pi.[ProductId] = p.[Id]
 ORDER BY pi.[DisplayOrder])
```

### 2b. `QR_FinalizeInventoryStock` SP — Pass 2 Surplus INSERT

File: `src/backend/Infrastructure/Data/Scripts/QR_SPs.sql` (lines 47-70)

Add to INSERT column list: `, ImageKey`  
Add to SELECT (after `p.State`):

```sql
,
(SELECT TOP 1 pi.[ImageKey]
 FROM dbo.ProductImages pi
 WHERE pi.ProductId = p.Id
 ORDER BY pi.DisplayOrder)
```

### 2c. `RFID_GetProductSnapshot` SP — Stock INSERT at scan-open

File: `src/backend/Infrastructure/Data/Scripts/RFID_SPs.sql` (lines 107-123)

Add to INSERT column list: `, ImageKey`  
Add to SELECT (after `p.State`):

```sql
,
(SELECT TOP 1 pi.[ImageKey]
 FROM dbo.ProductImages pi
 WHERE pi.ProductId = p.Id
 ORDER BY pi.DisplayOrder)
```

**Note:** SP signature (`@DeviceId`, `@TenantId`, `@StoreId`, `@UserId`, `@Notes`) is device-defined and must not change. Only the internal SQL changes.

### 2d. `RFID_InsInventoryStock` SP — Surplus INSERT at scan-close

File: `src/backend/Infrastructure/Data/Scripts/RFID_SPs.sql` (lines 295-318)

Same pattern as 2c — add `ImageKey` column + scalar subquery.

---

## 3. Handler Rewrites

### 3a. `GetInventoryScanProductsQuery` — REWRITE

**Before:** `COUNT` + page query with 3 OUTER APPLYs per row (lines 90-129). For a 20-row page, SQL Server executes up to 60 correlated subqueries. The `ImageKey` subquery crosses into `Products.WithDeleted() → ProductImages`, requiring a soft-delete filter bypass.

**After:** 3 queries, all on indexed columns, no cross-table joins in the page fetch.

#### Query 1 — COUNT (unchanged logic, same as before)

```csharp
var totalCount = await query.CountAsync(cancellationToken);
```

#### Query 2 — Page (snapshot-only, no JOINs)

```csharp
var rows = await query
    .Skip(...)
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
        s.StateAtClose,
        s.ImageKey,     // ← from snapshot column, no OUTER APPLY
    })
    .ToListAsync(cancellationToken);
```

Generated SQL: `SELECT ... FROM InventoryStockProductSnapshots WHERE ... ORDER BY ... OFFSET ... ROWS FETCH NEXT ... ROWS ONLY`  
Zero OUTER APPLYs, zero joins to live tables.

#### Query 3 — Scan-meta micro-batch (replaces 2 OUTER APPLYs)

```csharp
var productIds = rows.Select(r => r.ProductId).ToArray();

var scanMeta = await (
    from d in dbContext.InventoryStockDetails
    where d.InventoryStockId == request.InventoryStockId
          && productIds.Contains(d.ProductId)
    join u in dbContext.Users on d.CreatedBy equals (int?)u.Id into ug
    from user in ug.DefaultIfEmpty()
    orderby d.Created
    select new
    {
        d.ProductId,
        d.Created,
        // Project raw fields — DisplayName computed in C# to avoid untranslatable expressions
        FirstName = (string?)user.FirstName,
        LastName  = (string?)user.LastName,
        UserName  = (string?)user.UserName,
        Email     = (string?)user.Email,
    }
).ToListAsync(cancellationToken);
```

Generated SQL: `FROM InventoryStockDetails d LEFT JOIN AspNetUsers u ON d.CreatedBy = u.Id WHERE d.InventoryStockId = @id AND d.ProductId IN (@p1, @p2, ...) ORDER BY d.Created`

One SQL statement, `productIds.Length` params (≤ `PageSizeValue`, default 20). EF Core translates `Contains` on an in-memory array to `IN (...)`.

**Why raw fields, not DisplayName in projection:** EF Core cannot reliably translate `.Trim() != ""` or nested null-conditional string concatenation to SQL. Project simple nullable strings; compute the display name in C# after the query.

#### C# post-processing — pick first scan per product and compute display names

```csharp
var scanMetaByProduct = scanMeta
    .GroupBy(x => x.ProductId)
    .ToDictionary(g => g.Key, g =>
    {
        var first = g.First();   // already ordered by Created ASC
        var fullName = $"{first.FirstName} {first.LastName}".Trim();
        return new
        {
            first.Created,
            DisplayName = fullName.Length > 0 ? fullName : first.UserName ?? first.Email,
        };
    });
```

Dictionary lookup per DTO row — O(1), data is already ≤ PageSizeValue rows. No memory loading of thousands of products.

#### DTO assembly

```csharp
var dtos = rows.Select(r =>
{
    scanMetaByProduct.TryGetValue(r.ProductId, out var meta);
    return new InventoryProductDto
    {
        ...
        MainImageUrl = string.IsNullOrEmpty(r.ImageKey)
            ? null
            : cfSigningService.GetSignedImageUrls(r.ImageKey).Small,
        ScannedAt = meta?.Created,
        ScannedByUserName = meta?.DisplayName,
    };
});
```

#### FilterFoundOrMissing — UNCHANGED

Lines 160-184 use `IQueryable.Contains()` — EF Core translates this to an EXISTS/IN subquery. Already efficient, no changes needed.

---

### 3b. `GetQrScanLiveQuery` — PARTIAL REWRITE (Q1 + Q2 merge)

**Before:** 4 separate round trips. Q1 and Q2 both call `InventoryStocks.Where(s.Id == ...).FirstOrDefaultAsync()` — same table, same filter, different projections.

**After:** 3 round trips — Q1+Q2 merged, Q3 and Q4 unchanged.

#### Merged Q1+Q2 — single projection

```csharp
var header = await dbContext.InventoryStocks
    .AsNoTracking()
    .Where(s => s.Id == request.InventoryStockId && s.ScanType == InventoryScanType.QrCode)
    .Select(s => new
    {
        s.StoreName,
        s.CreatedBy,
        s.Status,
        TotalProducts        = s.ProductSnapshots.Count(ps => ps.Kind == SnapshotKind.Stock),
        ScannedUniqueProducts = s.Details.Select(d => d.ProductId).Distinct().Count(),
    })
    .FirstOrDefaultAsync(cancellationToken);
```

Generated SQL: single SELECT from `InventoryStocks` with two correlated COUNT subqueries. One round trip instead of two.

#### Q3 (participants) — UNCHANGED

```csharp
var participants = await dbContext.InventoryStockParticipants
    .AsNoTracking()
    .Where(p => p.InventoryStockId == request.InventoryStockId)
    .ProjectToType<ParticipantSummaryDto>()
    .ToListAsync(cancellationToken);
```

#### Q4 (recent items) — UNCHANGED; retains OUTER APPLY to ProductImages

The 20 most-recent scan details include surplus items that were physically scanned but are **not yet in the snapshot** (the snapshot is only finalized at scan-close). Therefore, `ImageKey` cannot be read from the snapshot here. The OUTER APPLY to `Products → ProductImages` is kept and fires at most `RecentItemsTake` (default 20) times — acceptable.

**Why not fix it:** The live dashboard Q4 is inherently a live-data query on an open scan. Fixing it would require a separate design (buffering images when the `RegisterQrScanItem` SSE event fires, or storing image key on `InventoryStockDetail`). Out of scope for this rewrite.

---

### 3c. `RegisterQrScanItemCommand` — UNCHANGED

The 4 sequential queries are:

- Q1: scan validation — single row, indexed primary key
- Q2: product lookup + ImageKey OUTER APPLY — single row, indexed barcode columns
- Q3: participant check — single row, composite index `(InventoryStockId, UserId)`
- Q4: duplicate check — `AnyAsync`, EXISTS on indexed `(InventoryStockId, ProductId)`

All 4 are single-row index lookups. Total time is ~4 × index seek latency, not a fan-out. Merging Q3+Q4 with a projection query would break EF change tracking needed to update `participant.ScansCount` atomically with the detail INSERT in `SaveChangesAsync`. The atomicity guarantee outweighs the marginal round-trip saving.

**`Expression<Func<Product, bool>>` barcode filter (line 65-70):** Must be preserved as-is — it is the dynamic barcode type switch (EPC / Code / CustomBarcode) that EF Core composes into the WHERE clause.

---

## 4. Out-of-Scope

| Handler                       | Why untouched                                                   |
| ----------------------------- | --------------------------------------------------------------- |
| `GetInventoryScanReportQuery` | Already clean: single `ProjectToType` + optional COUNT.         |
| `GetInventoryStocksQuery`     | List handler; no snapshot JOINs; no fan-out.                    |
| `FinalizeQrScanCommand`       | Delegates entirely to SP; only the SP SQL changes (§ 2b above). |

---

## 5. EF Core Parallelism Constraint

`DbContext` is NOT thread-safe. `Task.WhenAll` on the same context instance throws  
`"A second operation was started on this context instance before a previous operation completed"`.

All query-count reductions in this spec are achieved by **merging queries into fewer SQL statements**, not by parallelizing them. This is the correct approach for a single-request handler.

---

## 6. Relationship to Prior Spec

`docs/superpowers/specs/2026-05-31-inventory-stock-query-redesign.md` added weight-total columns to `InventoryStock` and introduced the DTO split. That work is **fully implemented** (confirmed: entity has all weight fields, SP has corresponding columns). This spec **extends** that work: it addresses the remaining read-path inefficiency (OUTER APPLYs in page queries) and the missing `ImageKey` on the snapshot entity. There is no overlap between the two specs.

---

## 7. Implementation Checklist

In order — do not skip or reorder:

1. [ ] Add `ImageKey` to `InventoryStockProductSnapshot` domain entity
2. [ ] Add `ImageKey` column config in `InventoryStockProductSnapshotConfiguration`
3. [ ] Run EF migration
4. [ ] Update `StartQrScanCommand.cs` raw SQL (§ 2a)
5. [ ] Update `QR_SPs.sql` — `QR_FinalizeInventoryStock` Pass 2 (§ 2b)
6. [ ] Update `RFID_SPs.sql` — `RFID_GetProductSnapshot` Stock INSERT (§ 2c)
7. [ ] Update `RFID_SPs.sql` — `RFID_InsInventoryStock` Surplus INSERT (§ 2d)
8. [ ] Rewrite `GetInventoryScanProductsQuery.cs` (§ 3a)
9. [ ] Rewrite `GetQrScanLiveQuery.cs` — merge Q1+Q2 (§ 3b)
10. [ ] Verify backend compiles with zero errors
11. [ ] Regenerate NSwag client if DTOs changed
