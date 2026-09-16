import { Component, computed, input } from '@angular/core';
import type { ProfitRankRowDto, SettlementUnit } from '@core/api/models';
import { injectT } from '@core/i18n';
import { EarningPipe, signToneClass } from '@shared/money';
import { EmptyState } from '@shared/ui';
import { Card } from 'primeng/card';
import { rankByUnit } from '../earnings-panel/earning-units';

/**
 * One ranking block — sellers or stores — by what each earned in one unit, most first, each with the
 * number of fişler that earned it.
 *
 * <p><b>One unit at a time.</b> A seller's gold and a seller's euros are two figures that cannot be
 * put in one order, so the panel above picks the unit and this ranks by it (see {@link rankByUnit}).</p>
 *
 * <p><b>A list, not a table, at every width.</b> A row here is a name, a figure and a count; a
 * `p-table` would buy column headers and cost the page its ability to fit a phone, which is the
 * screen a shop owner actually checks the day's takings on.</p>
 */
@Component({
  selector: 'app-profit-rank-list',
  imports: [Card, EarningPipe, EmptyState],
  templateUrl: './profit-rank-list.html',
})
export class ProfitRankList {
  protected readonly t = injectT();

  readonly title = input.required<string>();
  readonly rows = input.required<readonly ProfitRankRowDto[]>();

  /** The unit the rows are ranked by and printed in. */
  readonly unit = input.required<SettlementUnit>();

  /**
   * Names the server left blank — stores, whose names the client already holds.
   *
   * <p>Resolved here rather than joined server-side so a renamed branch reads correctly on an old
   * report: the figures are history, the name is current, and only one of those should be frozen.</p>
   */
  readonly labels = input<ReadonlyMap<number, string> | null>(null);

  readonly emptyMessage = input.required<string>();

  /** A loss is drawn as one; the figure carries its sign either way. */
  protected readonly signTone = signToneClass;

  protected readonly view = computed(() =>
    rankByUnit(this.rows(), this.unit()).map(({ row, amount, documentCount }) => ({
      key: `${row.id ?? 'none'}-${row.label}`,
      label: this.labelOf(row),
      documentCount,
      amount,
    })),
  );

  private labelOf(row: ProfitRankRowDto): string {
    if (row.label) return row.label;

    const resolved = row.id === null ? null : (this.labels()?.get(row.id) ?? null);

    return resolved ?? this.t('reports.profit.unnamed');
  }
}
