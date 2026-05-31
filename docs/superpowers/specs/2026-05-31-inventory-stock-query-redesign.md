# InventoryStock Query Redesign — Design Spec

**Date:** 2026-05-31  
**Branch:** feature/qr-inventory-scan-and-statechanged  
**Status:** Approved

---

## Problem Summary

The current `GetInventoryScanReportQuery` runs 3 DB round trips and loads ALL snapshot rows (10,000+ in production) into C# memory just to compute weight sums. Root cause: `InventoryStock` has only `StateChangedGrossWeightTotal` stored; the other 4 weight totals have no column, forcing in-memory LINQ aggregation on every request. The entire query/DTO layer is also over-sharing one fat DTO between list and report views, which adds unnecessary fields to every paginated list query.

---

## Section 1 — Entity: Add 4 Missing Weight Totals

**File:** `src/backend/Domain/InventoryStocks/InventoryStock.cs`

Add four `decimal` columns alongside the existing `StateChangedGrossWeightTotal`:

```csharp
public decimal StockGrossWeightTotal { get; set; }       // Total gross weight at time of scan
public decimal FoundGrossWeightTotal { get; set; }        // Sum of gross weights for Found products
public decimal MissingGrossWeightTotal { get; set; }      // Sum of gross weights for Missing products
public decimal SurplusGrossWeightTotal { get; set; }      // Sum of gross weights for Surplus products
```

These are set once at finalization (QR or RFID close) and never change. Default value 0.

**Rationale:** All 5 weight values are computed in the same finalization step. Persisting all 5 eliminates every future in-memory aggregation and snapshot JOIN.

---

## Section 2 — EF Configuration

**File:** `src/backend/Infrastructure/Data/Configurations/InventoryStockConfiguration.cs`

Add for each new column:

```csharp
builder.Property(e => e.StockGrossWeightTotal).HasPrecision(9, 3).HasDefaultValue(0m).HasSentinel(0m);
builder.Property(e => e.FoundGrossWeightTotal).HasPrecision(9, 3).HasDefaultValue(0m).HasSentinel(0m);
builder.Property(e => e.MissingGrossWeightTotal).HasPrecision(9, 3).HasDefaultValue(0m).HasSentinel(0m);
builder.Property(e => e.SurplusGrossWeightTotal).HasPrecision(9, 3).HasDefaultValue(0m).HasSentinel(0m);
```

Precision `(9, 3)` matches `StateChangedGrossWeightTotal` — sufficient for jewelry weights.

---

## Section 3 — EF Migration

```
dotnet ef migrations add AddInventoryStockWeightTotals \
  --project src/backend/Infrastructure \
  --startup-project src/backend/Api \
  --output-dir Data/Migrations
```

4 new `decimal(9,3) NOT NULL DEFAULT 0` columns. No existing data backfill needed — historical scans will show 0, which is acceptable (they already show 0 for `StateChangedGrossWeightTotal` too).

---

## Section 4 — Stored Procedure Updates

Both SPs already compute weight sums using `SUM(CAST(IIF(...)))` for `StateChangedGrossWeightTotal`. The exact same pattern is extended for 4 new values.

### 4a — QR SP (`QR_FinalizeInventoryStock`)

The `Stats` CTE (Pass 3) already has `StateChangedGrossWeightTotal`. `SnapshotKind` values confirmed: `Stock = 1`, `Surplus = 2`. Add 4 more expressions to the same CTE (mirror the existing `Found`/`Missing`/`Surplus` COUNT patterns, replacing `1` with `ISNULL(s.GrossWeight, 0)`):

```sql
-- Add to Stats CTE:
StockGrossWeightTotal    = SUM(CAST(IIF(s.Kind = 1,
                               ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 3))),
FoundGrossWeightTotal    = SUM(CAST(IIF(s.Kind = 1 AND s.StateAtClose = 1 AND dp.ProductId IS NOT NULL,
                               ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 3))),
MissingGrossWeightTotal  = SUM(CAST(IIF(s.Kind = 1 AND s.StateAtClose = 1 AND dp.ProductId IS NULL,
                               ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 3))),
SurplusGrossWeightTotal  = SUM(CAST(IIF(s.Kind = 2,
                               ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 3)))
```

Identity: `StockGrossWeightTotal = FoundGrossWeightTotal + MissingGrossWeightTotal + StateChangedGrossWeightTotal`  
(`MissingGrossWeightTotal` here is purely computed — not derived by subtraction — matching the `MissingCount` IIF pattern exactly.)

Then in the `UPDATE InventoryStocks SET ...`, map each CTE column to the new entity column with `ISNULL(..., 0)`.

### 4b — RFID SP (`RFID_InsInventoryStock`)

The `SnapshotStats` CTE (inside the final `UPDATE`) already has `StateChangedGrossWeightTotal`. Add 4 more alongside it using the same `IIF` patterns as the existing `FoundCount`/`MissingCount`/`SurplusCount` expressions — note RFID uses `StateAtClose IS NULL OR StateAtClose = 1` (not just `= 1`) because the RFID SP does not guarantee StateAtClose is set for every row before the stats CTE runs:

```sql
-- Add to SnapshotStats CTE:
StockGrossWeightTotal    = SUM(CAST(IIF(s.Kind = 1,
                               ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 3))),
FoundGrossWeightTotal    = SUM(CAST(IIF(s.Kind = 1 AND (s.StateAtClose IS NULL OR s.StateAtClose = 1)
                                        AND dp.ProductId IS NOT NULL,
                               ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 3))),
MissingGrossWeightTotal  = SUM(CAST(IIF(s.Kind = 1 AND (s.StateAtClose IS NULL OR s.StateAtClose = 1)
                                        AND dp.ProductId IS NULL,
                               ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 3))),
SurplusGrossWeightTotal  = SUM(CAST(IIF(s.Kind = 2,
                               ISNULL(s.GrossWeight, 0), 0) AS DECIMAL(9, 3)))
```

Then in the `UPDATE InventoryStocks SET ...`, include all 4 new columns.

---

## Section 5 — DTO Split

**Problem:** `InventoryStockSummaryDto` is used by both list and report. The list view doesn't need `notes`, `closedAt`, `createdByUserId`, or any of the 5 weight totals. Every paginated list query carries that dead weight.

### `InventoryStockListDto` (lean — for `GetInventoryStocks`)

```csharp
public sealed record InventoryStockListDto
{
    public int Id { get; init; }
    public InventoryStockStatus Status { get; init; }
    public InventoryScanType ScanType { get; init; }
    public string StoreName { get; init; } = string.Empty;
    public DateTimeOffset Created { get; init; }
    public string? CreatedByUserName { get; init; }   // resolved via Mapster from Participants

    // Counts (shown in list columns)
    public int StockAtCount { get; init; }
    public int TagsScanned { get; init; }
    public int FoundCount { get; init; }
    public int MissingCount { get; init; }
    public int SurplusCount { get; init; }
    public int StateChangedCount { get; init; }
    public decimal MatchPercentage { get; init; }

    // Participants (for QR scan "Scanned By" column)
    public IReadOnlyList<ParticipantSummaryDto> Participants { get; init; } = [];

    // Cancel info (for row tooltip)
    public bool AutoCanceled { get; init; }
    public string? CanceledReason { get; init; }
}
```

### `InventoryStockReportDto` (full — for `GetInventoryScanReport`)

```csharp
public sealed record InventoryStockReportDto
{
    public int Id { get; init; }
    public InventoryStockStatus Status { get; init; }
    public InventoryScanType ScanType { get; init; }
    public string StoreName { get; init; } = string.Empty;
    public DateTimeOffset Created { get; init; }
    public DateTimeOffset? ClosedAt { get; init; }
    public string? Notes { get; init; }
    public bool AutoCanceled { get; init; }
    public string? CanceledReason { get; init; }

    // Initiator identity
    public int? CreatedByUserId { get; init; }        // properly typed — replaces r['createdByUserId'] hack
    public string? CreatedByUserName { get; init; }

    // Counts
    public int StockAtCount { get; init; }
    public int TagsScanned { get; init; }
    public int FoundCount { get; init; }
    public int MissingCount { get; init; }
    public int SurplusCount { get; init; }
    public int StateChangedCount { get; init; }
    public decimal MatchPercentage { get; init; }

    // Weight totals (all persisted, zero memory aggregation)
    public decimal StockGrossWeightTotal { get; init; }
    public decimal FoundGrossWeightTotal { get; init; }
    public decimal MissingGrossWeightTotal { get; init; }
    public decimal SurplusGrossWeightTotal { get; init; }
    public decimal StateChangedGrossWeightTotal { get; init; }

    // Open QR scan progress
    public int? ScannedSoFar { get; init; }           // null for closed/RFID; COUNT from DB for open QR

    // Participants
    public IReadOnlyList<ParticipantSummaryDto> Participants { get; init; } = [];
}
```

**Note on `ScannedSoFar`:** Open QR scans need a live progress count. This stays as a separate `CountAsync` query (1 query total for open QR). Closed scans and RFID don't need it — null.

---

## Section 6 — Mapster Configuration

**File:** `src/backend/Application/InventoryStocks/Common/InventoryStockMappingConfig.cs`

`CreatedByUserName` is currently resolved via a post-processing in-memory loop in `GetInventoryStocksQueryHandler`. Move it into Mapster:

```csharp
// InventoryStock → InventoryStockListDto
TypeAdapterConfig<InventoryStock, InventoryStockListDto>.NewConfig()
    .Map(dest => dest.CreatedByUserName,
         src => src.Participants
             .Where(p => p.UserId == src.CreatedBy)
             .Select(p => p.DisplayName)
             .FirstOrDefault());

// InventoryStock → InventoryStockReportDto
TypeAdapterConfig<InventoryStock, InventoryStockReportDto>.NewConfig()
    .Map(dest => dest.CreatedByUserId, src => src.CreatedBy)
    .Map(dest => dest.CreatedByUserName,
         src => src.Participants
             .Where(p => p.UserId == src.CreatedBy)
             .Select(p => p.DisplayName)
             .FirstOrDefault())
    .Map(dest => dest.ScannedSoFar, src => (int?)null); // set manually by handler
```

---

## Section 7 — Query Handler Rewrites

### 7a — `GetInventoryStocksQuery`

**Before:** 1 query (`ProjectToPagedAsync`) + in-memory loop setting `CreatedByUserName`  
**After:** 1 query. `CreatedByUserName` resolved in Mapster. Loop deleted.

Key changes:

- Return type changes from `PagedList<InventoryStockSummaryDto>` to `PagedList<InventoryStockListDto>`
- EF Include: `Include(x => x.Participants)` must be present so Mapster can access them
- Delete the post-processing foreach loop (lines 59-63 in current file)

### 7b — `GetInventoryScanReportQuery`

**Before:** 3 round trips + 10,000+ rows loaded into memory  
**After:** 1 query for closed/RFID, 2 queries for open QR

```csharp
// Single query — all weight totals come from stored columns
var entity = await dbContext.InventoryStocks
    .Include(x => x.Participants)
    .FirstOrDefaultAsync(x => x.Id == request.Id);

if (entity is null)
    return Result.Failure<InventoryStockReportDto>(InventoryStockErrors.NotFound(request.Id));

var dto = entity.Adapt<InventoryStockReportDto>();

// Open QR only: live progress count (1 extra query)
// Each QR product scan writes one row to InventoryStockDetails — that's the scan progress counter.
if (entity.Status == InventoryStockStatus.Open && entity.ScanType == InventoryScanType.QrCode)
{
    var scannedSoFar = await dbContext.InventoryStockDetails
        .CountAsync(d => d.InventoryStockId == entity.Id);
    dto = dto with { ScannedSoFar = scannedSoFar };
}

return Result.Success(dto);
```

Zero memory aggregation. All sums come from `InventoryStock` columns directly.

### 7c — `GetInventoryScanProductsQuery`

**Before:** `AnyAsync` existence check + main query = 2 round trips  
**After:** 1 query. Infer not-found from empty result.

```csharp
// Before (delete this):
var exists = await dbContext.InventoryStocks.AnyAsync(x => x.Id == request.Id);
if (!exists) return Result.Failure<...>(InventoryStockErrors.NotFound(request.Id));

// After: execute main query; if empty and Id doesn't exist, return NotFound
var products = await dbContext.InventoryStockProductSnapshots
    .Where(s => s.InventoryStockId == request.Id)
    ...
    .ToListAsync();

if (products.Count == 0)
{
    // Distinguish "scan not found" from "scan has no products yet"
    var scanExists = await dbContext.InventoryStocks.AnyAsync(x => x.Id == request.Id);
    if (!scanExists)
        return Result.Failure<...>(InventoryStockErrors.NotFound(request.Id));
}
```

> Rationale: 99% of calls are for existing scans with products. Moving the existence check to the empty-result branch keeps the happy path at 1 query.

---

## Section 8 — Frontend Changes

### 8a — NSwag regeneration

After backend compiles: `dotnet run` → `npm run nswag`. This auto-updates `api-client.ts` with `InventoryStockListDto` and `InventoryStockReportDto`.

### 8b — `inventory-scan-list.ts`

Change type annotation from `InventoryStockSummaryDto` to `InventoryStockListDto` (3 occurrences). No logic changes — all fields it uses are present in the new lean DTO.

### 8c — `inventory-scan-report.ts`

Fix the `canManage()` bracket notation hack:

```typescript
// Before (line ~110):
this.core.session.user()?.id === r["createdByUserId"];

// After (type-safe):
this.core.session.user()?.id === r.createdByUserId;
```

Change DTO type annotation from `InventoryStockSummaryDto` to `InventoryStockReportDto`.

---

## Section 9 — Files Changed

| File                                                                                    | Change                                                   |
| --------------------------------------------------------------------------------------- | -------------------------------------------------------- |
| `Domain/InventoryStocks/InventoryStock.cs`                                              | + 4 weight total properties                              |
| `Infrastructure/Data/Configurations/InventoryStockConfiguration.cs`                     | + 4 column configs                                       |
| `Infrastructure/Data/Migrations/...AddInventoryStockWeightTotals.cs`                    | New migration                                            |
| `Infrastructure/Data/Scripts/QR_SPs.sql`                                                | + 4 weight total computations in FinalStats CTE + UPDATE |
| `Infrastructure/Data/Scripts/RFID_SPs.sql`                                              | + 4 weight total computations in CTEs + INSERT           |
| `Application/InventoryStocks/Common/InventoryStockListDto.cs`                           | New file                                                 |
| `Application/InventoryStocks/Common/InventoryStockReportDto.cs`                         | New file                                                 |
| `Application/InventoryStocks/Common/InventoryStockSummaryDto.cs`                        | **Delete**                                               |
| `Application/InventoryStocks/Common/InventoryStockMappingConfig.cs`                     | Update mappings for both new DTOs                        |
| `Application/InventoryStocks/GetInventoryStocks/GetInventoryStocksQuery.cs`             | Use ListDto, delete post-process loop                    |
| `Application/InventoryStocks/GetInventoryScanReport/GetInventoryScanReportQuery.cs`     | Full rewrite — single query                              |
| `Application/InventoryStocks/GetInventoryScanProducts/GetInventoryScanProductsQuery.cs` | Remove AnyAsync, move to empty-result branch             |
| `Api/Endpoints/InventoryStocks.cs`                                                      | Return type annotation updates (if any)                  |
| `src/angular/.../inventory-scan-list/inventory-scan-list.ts`                            | ListDto type, NSwag                                      |
| `src/angular/.../inventory-scan-report/inventory-scan-report.ts`                        | ReportDto type, fix `r['createdByUserId']`               |

---

## Section 10 — Performance Outcome

| Scenario                               | Before                               | After                          |
| -------------------------------------- | ------------------------------------ | ------------------------------ |
| Report load (closed scan, 5k products) | 3 round trips + 5,000 rows in memory | 1 round trip                   |
| Report load (open QR scan)             | 3 round trips + snapshot COUNT       | 2 round trips (entity + COUNT) |
| List page load                         | 1 query + in-memory foreach          | 1 query                        |
| Scan products load                     | 2 queries (AnyAsync + main)          | 1 query (2 only if empty)      |

---

## Open Questions / Constraints

1. **Historical data** — Existing closed scans will show `0` for the 4 new weight totals. This is acceptable — the SPs were never computing them before, so there's no "correct" value to backfill. The `StateChangedGrossWeightTotal` column has the same 0-for-old-data characteristic.

2. **`StockGrossWeightTotal` definition** — "Stock at count" weight = sum of gross weights of all products that existed in the store at scan start (all `Kind = Stock` snapshots). Confirmed consistent with how `StockAtCount` integer count is computed.

   Identity invariant (matches the existing count identity): `StockGrossWeightTotal = FoundGrossWeightTotal + MissingGrossWeightTotal + StateChangedGrossWeightTotal`
