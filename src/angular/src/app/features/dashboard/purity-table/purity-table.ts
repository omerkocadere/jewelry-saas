import { DecimalPipe } from '@angular/common';
import { Component, input } from '@angular/core';
import { injectT } from '@core/i18n';
import { FineGramPipe, GramPipe } from '@shared/money';
import { CardHeader, EmptyState } from '@shared/ui';
import { CardModule } from 'primeng/card';
import { TableModule } from 'primeng/table';

export interface PurityTableRow {
  label: string;
  purity: number;
  productCount: number;
  grossWeightGrams: number;
  fineCostGrams: number;
}

/**
 * One purity breakdown table (gold or silver) on the reports page. The two are structurally
 * identical — they differ only in title, data, the has column’s label, and footer totals.
 */
@Component({
  selector: 'app-purity-table',
  imports: [EmptyState, TableModule, CardModule, CardHeader, DecimalPipe, FineGramPipe, GramPipe],
  templateUrl: './purity-table.html',
})
export class PurityTable {
  protected readonly t = injectT();

  readonly title = input.required<string>();
  readonly rows = input.required<PurityTableRow[]>();
  readonly fineCostColumnLabel = input.required<string>();
  readonly totalProducts = input.required<number>();
  readonly totalGrossGrams = input.required<number>();
  readonly totalFineCostGrams = input.required<number>();
}
