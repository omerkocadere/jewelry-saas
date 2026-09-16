import { Component, computed, input } from '@angular/core';
import type { ProfitRankRowDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { EmptyState } from '@shared/ui';
import { Card } from 'primeng/card';
import { ProfitAmounts } from '../../shared/profit-amounts/profit-amounts';

/**
 * One ranking block — sellers or stores — busiest first, each with what it earned per unit.
 *
 * <p><b>A list, not a table, at every width.</b> A row here is a name, a count and a figure per unit;
 * a `p-table` would buy column headers and cost the page its ability to fit a phone, which is the
 * screen a shop owner actually checks the day's takings on.</p>
 */
@Component({
  selector: 'app-profit-rank-list',
  imports: [Card, EmptyState, ProfitAmounts],
  templateUrl: './profit-rank-list.html',
})
export class ProfitRankList {
  protected readonly t = injectT();

  readonly title = input.required<string>();
  readonly rows = input.required<readonly ProfitRankRowDto[]>();

  /**
   * Names the server left blank — stores, whose names the client already holds.
   *
   * <p>Resolved here rather than joined server-side so a renamed branch reads correctly on an old
   * report: the figures are history, the name is current, and only one of those should be frozen.</p>
   */
  readonly labels = input<ReadonlyMap<number, string> | null>(null);

  readonly emptyMessage = input.required<string>();

  protected readonly view = computed(() =>
    this.rows().map((row) => ({
      key: `${row.id ?? 'none'}-${row.label}`,
      label: this.labelOf(row),
      saleCount: row.saleCount,
      profits: row.profits,
    })),
  );

  private labelOf(row: ProfitRankRowDto): string {
    if (row.label) return row.label;

    const resolved = row.id === null ? null : (this.labels()?.get(row.id) ?? null);

    return resolved ?? this.t('reports.profit.unnamed');
  }
}
