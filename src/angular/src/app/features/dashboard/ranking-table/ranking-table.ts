import { DecimalPipe, formatNumber } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import { injectT } from '@core/i18n';
import { formatGrams, FineGramPipe } from '@shared/money';
import { EmptyState, UserName } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { Popover } from 'primeng/popover';
import { TableModule } from 'primeng/table';
import type { RankingMetric } from '../sales-calendar';
import { stockAction, StockAction, StockVerdict } from '../stock-action';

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
  fineValueGoldGrams: number;
  fineValueSilverGrams: number;
  /**
   * This row's share of everything sold in the window, 0-100, **measured in the caller's currently
   * selected `metric`** — a share of units when it's `count`, a share of grams when it's `gold` or
   * `silver`. Not the same number across metrics: a light-but-numerous line and a heavy-but-rare one
   * can trade places between a unit share and a weight share.
   */
  salesSharePercent: number;
  /**
   * This row's share of the stock **on the shelf right now**, 0-100, in the same metric as
   * {@link salesSharePercent} — so the two are directly comparable and the pair reads as one fact.
   *
   * Null where the dimension has no stock behind it: a seller does not hold inventory, and a column
   * of dashes would be a worse answer than no column. The caller supplies it from the inventory half
   * of the dashboard; nothing extra is fetched for it.
   */
  stockSharePercent: number | null;
  /** Mean days from creation to sale. Null when this row sold nothing in the window. */
  averageDaysToSell: number | null;
}

/**
 * The tone each verdict carries — and the reason two of the three carry none.
 *
 * Colour is reserved for the rows a jeweler should do something about. A category that holds more
 * of the case than it earns but turns over in six days needs nothing done to it, and painting it
 * the same amber as one nobody is buying taught the reader to ignore the colour.
 */
const ACTION_TONE: Record<StockAction, string> = {
  undersupplied: 'text-accent-success',
  oversupplied: 'text-accent-warn',
  balanced: 'text-muted-color',
};

/** Icon per verdict. Never colour alone — the glyph carries the same distinction. */
const ACTION_ICON: Record<StockAction, string> = {
  undersupplied: 'pi-arrow-up-right',
  oversupplied: 'pi-exclamation-triangle',
  balanced: 'pi-check',
};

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
    quantity: (row, locale) => formatGrams(row.fineValueGoldGrams, locale),
  },
  silver: {
    key: 'reports.rankingLeaderWeight',
    quantity: (row, locale) => formatGrams(row.fineValueSilverGrams, locale),
  },
};

/**
 * The dashboard's ranking table: what sold the most, by unit count or metal weight, over the
 * selected window — and what share of the shelf it occupies today.
 *
 * **Why the stock share is here, having once been kept out.** This was a leaderboard only, on the
 * grounds that `supply-table` already answers "is this over- or under-stocked" and repeating the
 * comparison with a different formula and a different unit was confusing rather than additive. That
 * held for the comparison as it was framed then, and stops holding once the two shares are the same
 * measure: both are percentages of the selected metric, read off the same row, and the reader
 * compares them by eye without converting anything.
 *
 * It also covers ground the supply table cannot. That table works on categories only, counts only,
 * and a 90-day rate expressed in months of cover; this one runs on all four dimensions, follows the
 * metric selector, and is the only place a jeweler can see that 22K is 12% of the case and 31% of
 * the sales. The two answer different questions on purpose — this one is mix, that one is timing.
 *
 * The two windows are not the same and are not meant to be: stock is *now*, sales are the last
 * twelve months. That is the comparison a jeweler wants — what I am holding against what has been
 * moving — and the help popover says so rather than leaving it to be inferred.
 */
@Component({
  selector: 'app-ranking-table',
  imports: [
    EmptyState,
    TableModule,
    CardModule,
    ButtonDirective,
    Popover,
    DecimalPipe,
    FineGramPipe,
    UserName,
  ],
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
   * The shop's own mean days to sell over the same window — what a row's shelf life is called slow
   * or fast *against*. Null while it has none, which suppresses the verdict column entirely.
   *
   * Passed in rather than averaged from the rows: those means are per row and unweighted, so
   * averaging them would let a category with four sales pull the baseline as hard as one with four
   * hundred. The server already divides once over every sale.
   */
  readonly averageDaysToSell = input.required<number | null>();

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

  /**
   * Whether any row can carry a stock share. Read off the data rather than taken as an input: the
   * caller already decides per dimension by leaving it null, so a second flag saying the same thing
   * is a second thing to keep in step.
   */
  protected readonly hasStockShare = computed(() =>
    this.rows().some((r) => r.stockSharePercent !== null),
  );

  /**
   * The rows as rendered: every original field, plus the verdict and the words that go with it.
   *
   * A projection rather than helper calls from the template, because each row needs six derived
   * values that all fall out of one `stockAction` call — computing them per binding would run that
   * call six times a row. The originals ride along untouched so `p-table`'s own sorting still works
   * on `stockSharePercent` and the rest.
   */
  protected readonly decorated = computed(() => {
    const baseline = this.averageDaysToSell();

    return this.rows().map((row) => ({
      ...row,
      ...this.verdictOf(row, stockAction(row, baseline)),
    }));
  });

  /** Whether any row earned a verdict — the same question as whether the column is worth a header. */
  protected readonly hasVerdict = computed(() =>
    this.decorated().some((row) => row.action !== null),
  );

  /**
   * The verdict turned into what the row actually renders: the cell, and the panel behind it.
   *
   * The arrow keeps pointing at the plain fact — this row's sales share above or below its stock
   * share — and only its *colour* follows the verdict. Direction is something the reader can check
   * against the two numbers beside it; whether it is a problem is not.
   *
   * **Figures, then a reading of them, then one instruction — and never a cause.** The panel once
   * said "normal for heavy, expensive stock" on the outpacing-but-slow case, which was an
   * explanation invented to fit: the row that triggered it, Kolye Ucu, averages 5 g a piece and is
   * the cheapest line in the shop. Weight and price are not in this table and nothing here can
   * infer them.
   *
   * **The reading is two sentences with separate keys, not one sentence per verdict.** Each states
   * one measurement, so each is true on its own terms — the single-sentence form had to describe a
   * *band* of shelf lives in one clause and ended up calling everything below the slow threshold
   * "faster than the overall average", which is false for the whole stretch between the mean and
   * 1.25× it. Splitting them also keeps a wrong phrase from spreading: it can only ever reach the
   * one clause it belongs to.
   */
  private verdictOf(row: RankingRow, verdict: StockVerdict | null) {
    const stock = row.stockSharePercent;
    const tone = verdict ? ACTION_TONE[verdict.action] : 'text-muted-color';

    // Blank on a tie as much as on a missing share: an arrow that cannot point sideways would claim
    // a direction the two numbers do not support.
    //
    // **Compared as rendered, not as raw floats — `!==` made this guard dead code.** The two
    // percentages are built from different numerators over different denominators (sales share
    // divides by the window's sold total, stock share by the case's), so two genuinely equal shares
    // arrive as 20.900000000000002 and 20.9 and the guard passed on every row. The reader saw two
    // identical "20,9%" cells with an arrow between them insisting the left one was larger — the
    // exact claim this exists to prevent. Both cells print through `number: '1.0-1'`, so that is
    // the resolution the arrow has to agree with.
    let arrowIcon = '';

    if (stock !== null && this.shareLabel(stock) !== this.shareLabel(row.salesSharePercent)) {
      arrowIcon = row.salesSharePercent > stock ? 'pi-arrow-up' : 'pi-arrow-down';
    }

    return {
      action: verdict?.action ?? null,
      tone,
      arrowIcon,
      statusIcon: verdict ? ACTION_ICON[verdict.action] : '',
      statusLabel: verdict ? this.t(`reports.action.${verdict.action}`) : '—',
      // Every figure quoted is one the reader can find in the same row, under the same column name,
      // so the advice can always be checked against the table rather than taken on faith.
      facts: verdict
        ? [
            this.t('reports.action.factShares', {
              stock: this.percent(stock!),
              sales: this.percent(row.salesSharePercent),
            }),
            this.t('reports.action.factDays', {
              days: this.round(row.averageDaysToSell!),
              average: this.round(this.averageDaysToSell()!),
            }),
          ]
        : [],
      reading: verdict
        ? [
            this.t(`reports.action.share.${verdict.share}`, {
              ratio: verdict.shareRatio === null ? '' : this.round(verdict.shareRatio, '1.0-1'),
            }),
            this.t(`reports.action.speed.${verdict.speed}`),
          ].join(' ')
        : this.t('reports.action.none'),
      advice: verdict ? this.t(`reports.action.do.${verdict.reason}`) : '',
    };
  }

  /**
   * A share exactly as its table cell prints it — the template's own `number: '1.0-1'`.
   *
   * Deliberately not {@link percent}, which widens to two decimals below 0.1 for the explanation
   * text: the arrow sits between the two *cells*, so it has to agree with the cells' resolution and
   * not with a more precise reading printed elsewhere.
   */
  private shareLabel(value: number): string {
    return formatNumber(value, this.locale, '1.0-1');
  }

  /**
   * A share for prose. Two decimals below 0.1, where one would round a real figure to "0%" and
   * leave the multiple beside it looking like a division by nothing.
   */
  private percent(value: number): string {
    return formatNumber(value, this.locale, value < 0.1 ? '1.0-2' : '1.0-1');
  }

  private round(value: number, digits = '1.0-0'): string {
    return formatNumber(value, this.locale, digits);
  }

  // rank, name, count, pure gold, sales share, average days — plus pure silver, stock share, and
  // the verdict with its own trigger column when those are shown.
  protected readonly columnCount = computed(
    () =>
      6 + (this.hasSilver() ? 1 : 0) + (this.hasStockShare() ? 1 : 0) + (this.hasVerdict() ? 2 : 0),
  );
}
