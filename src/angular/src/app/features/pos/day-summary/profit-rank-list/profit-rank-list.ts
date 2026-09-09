import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import type { ProfitRankRowDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FineGramPipe, signToneClass } from '@shared/money';
import { EmptyState } from '@shared/ui';
import { Card } from 'primeng/card';

/**
 * One ranking block — products, sellers or stores — biggest earner first.
 *
 * <p><b>A list, not a table, at every width.</b> A row here is a name and two numbers; a `p-table`
 * would buy column headers and cost the page its ability to fit a phone, which is the screen a shop
 * owner actually checks the day's takings on. The bar under each row carries the comparison a header
 * row would not have given anyway.</p>
 */
@Component({
  selector: 'app-profit-rank-list',
  imports: [EmptyState, FineGramPipe, Card],
  templateUrl: './profit-rank-list.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProfitRankList {
  /** Positive is better — the ordinary rule, and the inverse of a balance's colouring. */
  protected readonly signTone = signToneClass;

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

  /** The biggest profit on the list, so every bar is drawn against the same scale. */
  private readonly peak = computed(() =>
    this.rows().reduce((max, row) => Math.max(max, Math.abs(row.profit)), 0),
  );

  protected readonly view = computed(() =>
    this.rows().map((row) => ({
      key: `${row.id ?? 'none'}-${row.label}`,
      label: this.labelOf(row),
      saleCount: row.saleCount,
      profit: row.profit,
      // A loss draws nothing: the bar answers "how much of the total came from here", and a negative
      // share is not a length. The figure beside it already says so, in red.
      width: this.peak() > 0 && row.profit > 0 ? `${(row.profit / this.peak()) * 100}%` : '0%',
    })),
  );

  private labelOf(row: ProfitRankRowDto): string {
    if (row.label) return row.label;

    const resolved = row.id === null ? null : (this.labels()?.get(row.id) ?? null);

    return resolved ?? this.t('reports.profit.unnamed');
  }
}
