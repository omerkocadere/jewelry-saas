import { DecimalPipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import { injectT } from '@core/i18n';
import { FineGramPipe, GramPipe } from '@shared/money';
import { CardHeader, EmptyState } from '@shared/ui';
import { CardModule } from 'primeng/card';
import { TableModule } from 'primeng/table';

export interface DistributionTableRow {
  productCount: number;
  grossGoldGrams: number;
  grossSilverGrams: number;
  fineCostGoldGrams: number;
  fineCostSilverGrams: number;
  // First-column value; exactly one is present per row depending on `firstColumnField`.
  categoryName?: string;
  storeName?: string;
}

/**
 * One distribution table (by category or by store) on the reports page. The two are identical
 * except for the title and the first column — its label and which field it reads. Silver columns
 * render only when the tenant holds silver stock, so an all-gold jeweler keeps 4-column tables.
 */
@Component({
  selector: 'app-distribution-table',
  imports: [EmptyState, TableModule, CardModule, CardHeader, DecimalPipe, FineGramPipe, GramPipe],
  templateUrl: './distribution-table.html',
})
export class DistributionTable {
  protected readonly t = injectT();

  readonly title = input.required<string>();
  readonly rows = input.required<DistributionTableRow[]>();
  readonly firstColumnLabel = input.required<string>();
  readonly firstColumnField = input.required<'categoryName' | 'storeName'>();
  readonly hasSilver = input.required<boolean>();
  readonly totalProducts = input.required<number>();
  readonly totalGrossGold = input.required<number>();
  readonly totalGrossSilver = input.required<number>();
  readonly totalFineCostGold = input.required<number>();
  readonly totalFineCostSilver = input.required<number>();

  readonly colspan = computed(() => (this.hasSilver() ? 6 : 4));

  /** The first column reads a different field per table (categoryName vs storeName) — resolve it dynamically. */
  protected firstCol(item: DistributionTableRow): string {
    return item[this.firstColumnField()] ?? '';
  }
}
