import { DecimalPipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import { CategoryBreakdownDto } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { TableModule } from 'primeng/table';

/** One numeric column of the breakdown table — count + gross weight for a scan bucket. */
interface BreakdownColumn {
  /** i18n key for the column header. */
  labelKey: string;
  count: (row: CategoryBreakdownDto) => number;
  weight: (row: CategoryBreakdownDto) => number;
  /** Tailwind text color for the count, optionally driven by the value. */
  countClass: (row: CategoryBreakdownDto) => string;
}

/**
 * Per-category rollup table for a finalized scan report. Renders the scan's
 * Active / Found / Missing / Surplus / State-Changed buckets grouped by the frozen
 * snapshot category. Shared by QR and RFID reports; a category-scoped scan yields
 * a single row.
 */
@Component({
  selector: 'app-inventory-category-breakdown',
  imports: [DecimalPipe, TableModule],
  templateUrl: './inventory-category-breakdown.html',
})
export class InventoryCategoryBreakdown {
  protected readonly t = injectT();

  readonly breakdowns = input.required<CategoryBreakdownDto[]>();

  // Stable alphabetical order; a plain copy keeps the input array immutable.
  readonly rows = computed(() =>
    [...this.breakdowns()].sort((a, b) => a.categoryName.localeCompare(b.categoryName)),
  );

  protected readonly columns: readonly BreakdownColumn[] = [
    {
      labelKey: 'inventory.report.totalActive',
      count: (r) => r.stockAtCount,
      weight: (r) => r.stockGrossWeight,
      countClass: () => 'text-surface-800',
    },
    {
      labelKey: 'inventory.report.found',
      count: (r) => r.foundCount,
      weight: (r) => r.foundGrossWeight,
      countClass: () => 'text-emerald-600',
    },
    {
      labelKey: 'inventory.report.missing',
      count: (r) => r.missingCount,
      weight: (r) => r.missingGrossWeight,
      countClass: (r) => (r.missingCount > 0 ? 'text-red-600' : 'text-surface-800'),
    },
    {
      labelKey: 'inventory.report.surplus',
      count: (r) => r.surplusCount,
      weight: (r) => r.surplusGrossWeight,
      countClass: (r) => (r.surplusCount > 0 ? 'text-orange-600' : 'text-surface-800'),
    },
    {
      labelKey: 'inventory.report.stateChanged',
      count: (r) => r.stateChangedCount,
      weight: (r) => r.stateChangedGrossWeight,
      countClass: () => 'text-surface-800',
    },
  ];
}
