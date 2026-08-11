# Ranking table: remove the top-6 fold, keep it on the chart only

**Date:** 2026-08-10
**Status:** Approved

## Context

The sales dashboard's ranking table (`app-ranking-table`) and its month × dimension mix chart
both read the same per-dimension arrays (`SalesReportDto.ByPurity/ByCategory/ByStore/BySeller`).
Today, `SalesWindow.BuildSeries` folds every dimension down to the top 6 values (by the last
12 months' sale count) plus one synthetic "Diğer" row that sums everything past the top 6. Purity
is exempt from the *ranking* (it re-sorts the kept 6 by karat value afterwards) but is not exempt
from the *cap* — a tenant selling both metals can have up to 10 distinct purities, and only 6
survive individually.

The fold exists for the chart: past ~7-8 series a categorical color palette stops being
distinguishable and a multi-line chart becomes unreadable. But the ranking table has no such
constraint — it is a scrollable list of rows, not a fixed set of colors — and a tenant with more
than 6 categories (this project's test tenant has 11) currently cannot see the smaller ones
individually; they are invisible inside "Diğer," which also erases their per-row averages, gaps,
and identity.

## Goal

The ranking table shows every individual value of the selected dimension, with no cap and no
folded "Diğer" catch-all row. The mix chart keeps its top-6 + "Diğer" folding for the same
readability reason as before, computed client-side from the same (now-unfolded) data the table
already has, instead of arriving pre-folded from the server.

## Approach

Move the fold from the backend to the frontend, and only apply it where it is actually needed
(the chart). The backend's `SalesWindow.BuildSeries` keeps its ranking/ordering behavior — nominal
dimensions sorted by recent sale count descending, purity re-sorted ascending by karat/millesimal
value — but stops truncating and stops emitting a folded row. `SalesReportDto`'s four series lists
become complete: one entry per distinct value that had at least one sale in the 24-month window.

The ranking table then needs no special-casing at all: every row it receives is a real value,
and it renders exactly what it's given. The mix chart, which is the only remaining consumer that
cares about series count, does its own top-N-plus-other reduction in `sales-panel.ts`, using the
same "rank by recent sale count" data that's already on each row (`totalSaleCount`) and re-sorting
by id when the active dimension is purity.

## Backend changes

**`SalesWindow.cs`** (`src/backend/Application/Reports/GetSalesReport/SalesWindow.cs`)

- `BuildSeries` no longer calls `Take(MaxSeries)` or builds a folded row. It ranks all
  accumulators by `RecentCount` descending, then (when `ordinal` is true) re-sorts the full list
  by `Id` ascending — same two-step behavior as today, just applied to every row instead of the
  first 6.
- `MaxSeries`, `SeriesAccumulator.Merge`, and the fold branch are deleted — none of it is
  reachable once truncation is gone.
- Doc comments that reference "the top `MaxSeries`" or the eight-hue palette ceiling are rewritten
  or removed; that reasoning moves to the frontend fold, which is where it now applies.

**`SalesReportDto.cs`** (`src/backend/Application/Reports/Common/SalesReportDto.cs`)

- `SalesSeriesDto.IsOther` is deleted. The backend never produces a folded row anymore, so a field
  that would always read `false` is dead weight rather than a real signal — matching the "write it
  right, not patched" rule against leaving unused fields on a DTO.
- `Id`'s doc comment drops the "`null` for the folded row" clause (still `null` for a no-purity
  FixedCost sale and for pre-metadata sales).
- `ByCategory`/`ByStore`/`BySeller` doc comments ("best-selling first") stay accurate — the order
  is unchanged, only the length changes.

**API contract**

- Removing `IsOther` changes the OpenAPI shape, so the Orval client must be regenerated
  (`npm run api`, backend listening — two terminals per the project's standing instructions).

## Frontend changes

**`ranking-table.ts` / `ranking-table.html`**
(`src/angular/src/app/features/dashboard/ranking-table/`)

- `RankingRow.isOther` is removed.
- The rank column (`item.isOther ? '—' : index + 1`) becomes unconditional — every row gets a
  rank number.
- The dimmed-label styling for the folded row (`[class.text-muted-color]="item.isOther"`) is
  removed.
- `leader`'s `.filter((r) => !r.isOther)` is removed — every row is now eligible to be the leader
  (this was already true in practice for every dimension except a tenant with a literal "Diğer"
  bucket beating everything else, which no longer exists).

**`sales-panel.ts`** (`src/angular/src/app/features/dashboard/sales-panel/sales-panel.ts`)

- `rankingRows` is unchanged in shape; it now maps over the complete `dimensionRows()` instead of
  a pre-folded subset, so every category/purity/store/seller with a sale in the window gets its
  own row.
- A new private computed/function builds the chart's series list from `dimensionRows()`:
  1. Sort by `totalSaleCount` descending.
  2. Keep the first 6.
  3. If there are more, sum the remaining rows' `monthlySaleCounts` / `monthlyPureGoldGrams` /
     `monthlyPureSilverGrams` element-wise into one synthetic entry labeled via
     `t('reports.other')`.
  4. When the active dimension is `'purity'`, re-sort the kept 6 (not the synthetic row) by `id`
     ascending, same as the backend used to.
- This function returns a small local shape (`{ label: string; monthly: (metric) => number[] }` or
  equivalent) rather than reusing `SalesSeriesDto` — the generated model no longer has an "other"
  concept, and the chart doesn't need the ranking-table-only fields (`salesSharePercent`, etc.).
  `mixConfig` is updated to build its series from this instead of `dimensionRows()` directly.
- `stockShares` and `seriesLabel` are unaffected — both already operate correctly over a partial
  or complete `dimensionRows()` list; `seriesLabel`'s `if (row.isOther)` branch is deleted since
  `SalesSeriesDto` no longer has that field, but `t('reports.other')` itself stays in use (now
  referenced directly by the new chart-fold code instead).

## Testing

**Backend** (`src/backend/Tests/Reports/SalesWindowTests.cs`)

- Delete: `Folding_KeepsTheTopSix_AndSweepsTheRestIntoOneRow`,
  `Folding_PreservesTheGrandTotal_SoTheStackMatchesTheTrend`, `NoFoldedRow_WhenEverythingFits`,
  `FoldedRow_IsNeverFlaggedDeleted` — each asserts truncation or folded-row behavior that no
  longer exists.
- Trim: `NullIdRows_StayApartByLabel` and `Ordinal_SortsByPurityValue_WithTheNoPurityBucketLast`
  each drop their one `Assert...(s.IsOther)` line; the rest of each test (identity separation,
  ordinal sort order) still applies unchanged.
- No new backend tests are needed — "return everything, ranked" is the existing ranking behavior
  minus a `Take`, already covered by `Nominal_SortsByVolume_...` and `Ordinal_SortsByPurityValue_...`.

**Frontend**

- New unit tests for the chart-fold helper in `sales-panel.ts`: keeps top 6 by `totalSaleCount`,
  sums the remainder correctly (counts and both metals), re-sorts by id when folding purity,
  produces no synthetic row when there are 6 or fewer values.
- `dashboard-analytics.spec.ts` has no existing `isOther`/fold assertions (confirmed by search),
  so no changes required there beyond whatever the normal build/lint pass catches.

## Out of scope

- **Dead-stock visibility.** A category/purity/store/seller with stock but zero sales in the
  24-month window still never appears as its own row (it has no cell to group from in the first
  place — this is independent of the fold and was already true before this change). Today it is
  only visible when it happens to land inside an existing "Diğer" bucket; after this change it is
  not visible at all. This is a separate, real gap, deliberately deferred.
- **Row-count ceiling.** No cap is introduced for dimensions with many distinct values (seller,
  in particular, can grow with a tenant's staff turnover over 24 months). Category/purity/store
  are bounded by the domain itself; if seller-dimension row count becomes a real problem, it gets
  handled separately (e.g. table pagination), not by reintroducing a fold.

## Verification

- `dotnet build src/backend/Api` — zero errors.
- `dotnet test src/backend/Tests` — green, including the trimmed `SalesWindowTests`.
- `cd src/angular && npm run lint` — no new warnings.
- `cd src/angular && npm run build` — prod build succeeds.
- Manual check against the test tenant (TenantId 2 in the test DB) used during discovery: the
  category ranking table should show all ~10-11 categories (today it shows 6 + "Diğer"), and the
  mix chart should still show at most 7 lines.
