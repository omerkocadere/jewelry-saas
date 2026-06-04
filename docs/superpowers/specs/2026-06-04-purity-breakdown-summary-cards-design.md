# Purity Breakdown in Inventory Summary Cards

**Date:** 2026-06-04  
**Status:** Approved

---

## Context

The inventory scan report page (`/inventory/:id`) shows 7 summary cards with total counts and gross weights per category (StockAt, Found, Missing, Surplus, StateChanged, TagsScanned, Match%). Store managers need a breakdown by metal type (Gold/Silver) and purity (14K, 18K, 925, etc.) inside each card, so they can immediately see which karat is missing, found, or surplus without drilling into the product table.

The `InventoryStockProductSnapshot` table already stores `MetalType` and `Purity` for every row — old scans included — so this feature works retroactively with no migration.

---

## Decisions

| Question | Decision | Reason |
|---|---|---|
| Which cards get breakdown? | All 7 | User request |
| Metal type + purity or purity only? | Both (Gold › 14K, Silver › 925) | User request |
| Zero-value groups hidden? | Yes | User request |
| Old scan support? | Automatic — data already exists | `MetalType` + `Purity` always stored in snapshots |
| Pre-computed vs runtime GROUP BY? | Runtime | 1 query on indexed small dataset; pre-compute only justified for list-page aggregates |
| New entity/migration? | No | Read-side only |
| SP changes? | No | GROUP BY in query handler |

---

## Backend

### New DTO — `PurityBreakdownDto`

**File:** `src/backend/Application/InventoryStocks/Common/PurityBreakdownDto.cs`

```csharp
public record PurityBreakdownDto
{
    public MetalType MetalType { get; init; }
    public Karat Purity { get; init; }

    public int StockAtCount { get; init; }
    public decimal StockGrossWeight { get; init; }

    public int FoundCount { get; init; }
    public decimal FoundGrossWeight { get; init; }

    public int MissingCount { get; init; }
    public decimal MissingGrossWeight { get; init; }

    public int SurplusCount { get; init; }
    public decimal SurplusGrossWeight { get; init; }

    public int StateChangedCount { get; init; }
    public decimal StateChangedGrossWeight { get; init; }

    public int TagsScannedCount { get; init; }
    public decimal TagsScannedGrossWeight { get; init; }
}
```

### Updated DTO — `InventoryStockReportDto`

**File:** `src/backend/Application/InventoryStocks/Common/InventoryStockReportDto.cs`

Add one property:
```csharp
public IReadOnlyList<PurityBreakdownDto> PurityBreakdowns { get; init; } = [];
```

### Updated Query — `GetInventoryScanReportQuery`

**File:** `src/backend/Application/InventoryStocks/GetInventoryScanReport/GetInventoryScanReportQuery.cs`

After the existing report DTO is assembled, execute a second query:

```csharp
var breakdowns = await dbContext.Database
    .SqlQuery<PurityBreakdownDto>($"""
        SELECT
            s.MetalType,
            s.Purity,
            SUM(CASE WHEN s.Kind = 1 THEN 1 ELSE 0 END) AS StockAtCount,
            SUM(CASE WHEN s.Kind = 1 THEN s.GrossWeight ELSE 0 END) AS StockGrossWeight,
            SUM(CASE WHEN s.Kind = 1 AND d.ProductId IS NOT NULL
                     AND (s.StateAtClose IS NULL OR s.StateAtClose = 1) THEN 1 ELSE 0 END) AS FoundCount,
            SUM(CASE WHEN s.Kind = 1 AND d.ProductId IS NOT NULL
                     AND (s.StateAtClose IS NULL OR s.StateAtClose = 1) THEN s.GrossWeight ELSE 0 END) AS FoundGrossWeight,
            SUM(CASE WHEN s.Kind = 1 AND d.ProductId IS NULL
                     AND (s.StateAtClose IS NULL OR s.StateAtClose = 1) THEN 1 ELSE 0 END) AS MissingCount,
            SUM(CASE WHEN s.Kind = 1 AND d.ProductId IS NULL
                     AND (s.StateAtClose IS NULL OR s.StateAtClose = 1) THEN s.GrossWeight ELSE 0 END) AS MissingGrossWeight,
            SUM(CASE WHEN s.Kind = 1 AND s.StateAtClose IS NOT NULL
                     AND s.StateAtClose != 1 THEN 1 ELSE 0 END) AS StateChangedCount,
            SUM(CASE WHEN s.Kind = 1 AND s.StateAtClose IS NOT NULL
                     AND s.StateAtClose != 1 THEN s.GrossWeight ELSE 0 END) AS StateChangedGrossWeight,
            SUM(CASE WHEN s.Kind = 2 THEN 1 ELSE 0 END) AS SurplusCount,
            SUM(CASE WHEN s.Kind = 2 THEN s.GrossWeight ELSE 0 END) AS SurplusGrossWeight,
            SUM(CASE WHEN d.ProductId IS NOT NULL THEN 1 ELSE 0 END) AS TagsScannedCount,
            SUM(CASE WHEN d.ProductId IS NOT NULL THEN s.GrossWeight ELSE 0 END) AS TagsScannedGrossWeight
        FROM InventoryStockProductSnapshots s
        LEFT JOIN InventoryStockDetails d
            ON d.InventoryStockId = s.InventoryStockId AND d.ProductId = s.ProductId
        WHERE s.InventoryStockId = {request.Id} AND s.TenantId = {tenantId}
        GROUP BY s.MetalType, s.Purity
        """)
    .ToListAsync(cancellationToken);
```

Assign to `report.PurityBreakdowns = breakdowns.AsReadOnly()`.

**StateAtClose = 1** corresponds to `ProductState.Active`. Verify the integer value against `src/backend/Domain/Products/ProductState.cs` before writing the query — if the enum has no explicit values, C# defaults Draft=0, Active=1, Archived=2, Sold=3, Deleted=4. Use a C# constant or `(int)ProductState.Active` as a parameter rather than hardcoding `1` to stay resilient to enum reorders.

---

## Frontend

### New Component — `inventory-summary-card`

**File:** `src/angular/src/app/features/inventory/inventory-scan-report/inventory-summary-card.ts`  
**Template:** `inventory-summary-card.html`

#### Data interfaces

```typescript
export interface InventorySummaryCardData {
  title: string;
  icon: string;
  iconColor: TailwindColor;
  category?: InventoryScanProductType; // undefined = non-clickable card

  // Main metric — mutually exclusive display modes
  count?: number;            // TagsScanned, StockAt, Found, Missing, Surplus, StateChanged
  grossWeight?: number;      // shown alongside count (right-aligned)
  matchPercentage?: number;  // Match% card — shows "85.3%" instead of count
  matchLabel?: string;       // Match% card — "2,847 / 3,342" subtitle

  breakdowns: PurityBreakdownEntry[];
}

export interface PurityBreakdownEntry {
  metalType: MetalType;
  purity: Karat;
  count: number;
  grossWeight: number;
  matchPercentage?: number; // Match% card only — FoundCount / StockAtCount × 100
}
```

#### Card anatomy

```
┌────────────────────────────────────┐
│  [icon]  Bulunan                   │
│                                    │
│  2,847               1,234.50 gr  │
│ ─────────────────────────────────  │  ← rendered only when breakdowns.length > 0
│  Altın                             │
│   18K  ·  1,200 adet  ·  580.20 gr│
│   14K  ·    800 adet  ·  320.80 gr│
│  Gümüş                             │
│   925  ·    847 adet  ·  333.50 gr│
└────────────────────────────────────┘
```

Match% card:
```
┌────────────────────────────────────┐
│  [icon]  Eşleşme %                 │
│                                    │
│  85.3%          2,847 / 3,342     │
│ ─────────────────────────────────  │
│  Altın                             │
│   18K  ·  92.1%                    │
│   14K  ·  78.5%                    │
└────────────────────────────────────┘
```

#### Zero-value filtering (frontend, per card)

Each card's `breakdowns` are filtered before display. The relevant field per card:

| Card | Filter field |
|---|---|
| StockAt | `count > 0` (StockAtCount) |
| Found | `count > 0` (FoundCount) |
| Missing | `count > 0` (MissingCount) |
| Surplus | `count > 0` (SurplusCount) |
| StateChanged | `count > 0` (StateChangedCount) |
| TagsScanned | `count > 0` (TagsScannedCount) |
| Match% | `matchPercentage != null && StockAtCount > 0` |

If all purities under a MetalType group are filtered out, the group header is also hidden.

#### i18n

No new keys needed:
- Metal group headers: `productForm.metalTypeGold` → "Altın", `productForm.metalTypeSilver` → "Gümüş"
- Karat labels: use purity value directly (`'14K'`, `'925'`) — already human-readable
- Count unit: add `inventory.summaryCard.countUnit` key to all 6 i18n files → tr-TR: "adet", en-US: "pcs", de-DE: "Stk."

#### Updated `summaryCards()` computed signal

**File:** `src/angular/src/app/features/inventory/inventory-scan-report/inventory-scan-report.ts`

Replace `ReportCardData` (which extended generic `SummaryCardData`) with `InventorySummaryCardData`. The signal slices `r.purityBreakdowns` for each card:

- **StockAt**: `{ count: StockAtCount, grossWeight: StockGrossWeight }` per breakdown entry
- **Found**: `{ count: FoundCount, grossWeight: FoundGrossWeight }`
- **Missing**: `{ count: MissingCount, grossWeight: MissingGrossWeight }`
- **Surplus**: `{ count: SurplusCount, grossWeight: SurplusGrossWeight }`
- **StateChanged**: `{ count: StateChangedCount, grossWeight: StateChangedGrossWeight }`
- **TagsScanned**: `{ count: TagsScannedCount, grossWeight: TagsScannedGrossWeight }`
- **Match%**: `{ matchPercentage: FoundCount/StockAtCount×100, matchLabel: "X / Y", breakdowns: [{matchPercentage: ...}] }` — StockAtCount=0 entries excluded

Sort breakdowns: Gold before Silver (enum order), within group by numeric purity descending (22K before 18K before 14K; 999 before 925 before 835).

#### Updated HTML

**File:** `src/angular/src/app/features/inventory/inventory-scan-report/inventory-scan-report.html`

Replace `<app-summary-card>` with `<app-inventory-summary-card>` in the summary card grid section. Button wrapper logic stays the same (clickable vs non-clickable based on `card.category`).

#### Reused helpers

- `getKaratLabel(purity)` from `src/angular/src/app/features/products/product-list/product-helpers.ts` — returns `'14K (585)'`; use `purity` value directly for short label instead
- `KARAT_OPTIONS` from same file — use for sort order

---

## NSwag Regeneration

After backend changes, regenerate the API client:
```
Terminal 1: cd src/backend/Api && dotnet run
Terminal 2: cd src/angular && npm run nswag
```

---

## Verification

1. `GET api/inventorystocks/{id}` — response includes `purityBreakdowns: [...]` array with correct counts matching the product table
2. Open a **new closed scan** — all 7 cards show purity breakdown sections
3. Open an **old closed scan** — same, retroactive (data was always stored)
4. Open a **canceled scan** — breakdown section not rendered (canceled state shows empty state instead of cards)
5. Open a scan where tenant has only Gold products — Silver group absent
6. A card category where a purity has zero items — that purity row is hidden
7. Match% card shows per-purity percentages, StockAtCount=0 purities excluded
8. Angular compiles with zero errors (`ng build`)
