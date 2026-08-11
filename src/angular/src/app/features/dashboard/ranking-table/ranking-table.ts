import { DecimalPipe, formatNumber } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import { injectT } from '@core/i18n';
import { formatGrams, GramPipe } from '@shared/pipes/gram.pipe';
import { UserName } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { Popover } from 'primeng/popover';
import { TableModule } from 'primeng/table';

/** The three metrics the whole sales section switches between — the panel imports this one. */
export type RankingMetric = 'count' | 'gold' | 'silver';

export interface RankingRow {
  /** Already resolved for the active language by the caller — this component never translates data. */
  label: string;
  /**
   * The person behind this row has left. Only ever true on the seller dimension — the caller gates
   * it, since purity, category and store have no user behind them. The label is the seller's name as
   * snapshotted at sale time and stays exactly as it was; this only marks it.
   */
  isDeleted: boolean;
  saleCount: number;
  pureGoldGrams: number;
  pureSilverGrams: number;
  /**
   * This row's share of everything sold in the window, 0-100, **measured in the caller's currently
   * selected `metric`** — a share of units when it's `count`, a share of grams when it's `gold` or
   * `silver`. Not the same number across metrics: a light-but-numerous line and a heavy-but-rare one
   * can trade places between a unit share and a weight share.
   */
  salesSharePercent: number;
  /** Mean days from creation to sale. Null when this row sold nothing in the window. */
  averageDaysToSell: number | null;
}

/**
 * Per metric: the sentence the leader line uses, and the quantity the share next to it was measured
 * from. "324 units" and "1,423.15 g" need different wording to stay honest about which number backs
 * that percentage, so the two travel together rather than being branched on at the point of use.
 */
const LEADER_LINE: Record<
  RankingMetric,
  { key: string; quantity: (row: RankingRow, locale: string) => string }
> = {
  count: { key: 'reports.rankingLeader', quantity: (row) => String(row.saleCount) },
  gold: {
    key: 'reports.rankingLeaderWeight',
    quantity: (row, locale) => formatGrams(row.pureGoldGrams, locale),
  },
  silver: {
    key: 'reports.rankingLeaderWeight',
    quantity: (row, locale) => formatGrams(row.pureSilverGrams, locale),
  },
};

/**
 * The dashboard's ranking table: what sold the most, by unit count or metal weight, over the
 * selected window.
 *
 * Deliberately just a leaderboard. Whether the shelf is over- or under-stocked relative to how a
 * category sells is a different question, answered by `supply-table` (months of cover) — that table
 * already reads the stock and sales counts on matched time windows, and duplicating that comparison
 * here with a different formula and a different unit was confusing rather than additive.
 */
@Component({
  selector: 'app-ranking-table',
  imports: [TableModule, CardModule, ButtonDirective, Popover, DecimalPipe, GramPipe, UserName],
  templateUrl: './ranking-table.html',
})
export class RankingTable {
  protected readonly t = injectT();
  private readonly locale = inject(LOCALE_ID);

  readonly title = input.required<string>();
  readonly rows = input.required<RankingRow[]>();
  readonly firstColumnLabel = input.required<string>();
  readonly hasSilver = input.required<boolean>();
  /** Which unit `salesSharePercent` is measured in — drives the leader line's wording, since "324
   * units" and "1,423.15 g" need different sentences to stay honest about which number backs the
   * percentage next to it. */
  readonly metric = input.required<RankingMetric>();

  /**
   * The headline above the table, already worded for the selected metric — see {@link LEADER_LINE}.
   *
   * The leader is picked by the highest `salesSharePercent`, not by table position: the rows arrive
   * pre-sorted for display, and for most dimensions that is volume order, where position 0 and the
   * true leader coincide — but purity sorts ascending by karat instead (8K before 14K reads
   * naturally), so its position 0 is whichever karat happens to be lowest, not whichever sold the
   * most.
   */
  protected readonly leaderLine = computed(() => {
    const [first, ...rest] = this.rows();
    if (!first) return null;

    const top = rest.reduce(
      (best, r) => (r.salesSharePercent > best.salesSharePercent ? r : best),
      first,
    );
    const { key, quantity } = LEADER_LINE[this.metric()];

    return this.t(key, {
      name: top.label,
      count: quantity(top, this.locale),
      share: formatNumber(top.salesSharePercent, this.locale, '1.0-0'),
    });
  });

  // rank, name, count, pure gold, sales share, average days — plus pure silver when it is shown.
  protected readonly columnCount = computed(() => (this.hasSilver() ? 7 : 6));
}
