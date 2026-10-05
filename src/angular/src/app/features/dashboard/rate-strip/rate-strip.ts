import { Component, computed, input, signal } from '@angular/core';
import type { SalesReportDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { CardGrid, deltaBadge, SummaryCard, SummaryCardData } from '@shared/ui';
import { valueKindOf } from '../dashboard-format';
import { RATE_DAYS, rateAtGrain, sellingRate } from '../pulse-metrics';
import {
  DailyPoint,
  percentChange,
  pulseWindow,
  PulsePeriod,
  RankingMetric,
  sumRange,
  sumTotals,
  toDayNumber,
  Totals,
  valueOf,
} from '../sales-calendar';
import { SelectorField } from '../selector-field';
import { labelledOptions } from '../selectors';

/**
 * The metric's slot in the `reports.added{Gold,Silver,Count}` labels.
 *
 * **A weight card must name the weight it means** — the same rule, and the same words for the same
 * quantity, as the twelve-month cards' "Satılan has altın".
 */
const ADDED_LABEL: Record<RankingMetric, string> = {
  gold: 'reports.addedGold',
  silver: 'reports.addedSilver',
  count: 'reports.addedCount',
};

/**
 * How fast the shop is selling, and what came into the case — the baselines the analysis opens on.
 *
 * **A pace, measured over thirty days and quoted per day, week or month.** The selector picks the
 * unit and the window the intake tile covers; it never shortens the measurement. A "daily rate"
 * taken over one actual day is a rate with a sample size of one.
 *
 * **Here, and not on the owner's panel, where these tiles used to sit.** Beside a day's own figures
 * they were a second set of numbers against a second baseline — "Günlük hız 9,56 gr, -%57" a line
 * under "Bugün 0,93 gr, -%90" — and the reader could not tell which thirty days either percentage
 * meant. The panel's table now prints this same pace as a line of its own ("Normal bir gün"), and
 * the direction that pace is moving in belongs with the trends.
 *
 * **Rendered above the twelve-month section and outside its `isCollecting` gate.** That gate exists
 * because a trend line and a year-over-year percentage are lies under ten sales — but a pace is true
 * from a shop's first month, and it is the only figure on this page a new tenant could read at all.
 *
 * **Everything here is arithmetic on data already in hand**, so switching the unit issues no request.
 */
@Component({
  selector: 'app-rate-strip',
  // A component host has no display of its own, and a vertical margin on an inline box is dropped —
  // so as a direct child of the panel's `space-y-4` this section rendered flush against the cards
  // below it, with the margin computed and silently ignored. Every neighbour that looks fine is
  // simply blockified by a flex or grid parent. Set here rather than at the call site: this is a
  // page section wherever it is placed, and the next consumer should not have to rediscover why.
  host: { class: 'block' },
  imports: [SelectorField, SummaryCard, CardGrid],
  templateUrl: './rate-strip.html',
})
export class RateStrip {
  /**
   * The section heading, already translated — "Satış hızı".
   *
   * Handed in rather than left on the parent, because it shares a line with the period selector and
   * the selector is this component's: two elements in two templates cannot sit in one flex row.
   */
  readonly heading = input.required<string>();

  readonly sales = input.required<SalesReportDto>();

  /**
   * The daily series the panel already derived, rather than a second derivation of it here: the
   * parent renders this strip and reads the same two series for its own charts, so deriving them
   * twice would be two copies to keep in step for no gain.
   */
  readonly soldPoints = input.required<readonly DailyPoint[]>();

  /**
   * The intake half, for the added card. **Null while the inventory report is still loading or
   * errored** — which is not the same as an empty series, and is why this is nullable rather than
   * defaulting to `[]`: a card reading "0 added today" that becomes "18" a second later is worse
   * than one that arrives late.
   */
  readonly addedPoints = input.required<readonly DailyPoint[] | null>();

  /** Follows the page's one metric selector, so every figure on the screen is in the same unit. */
  readonly metric = input.required<RankingMetric>();

  protected readonly t = injectT();

  /**
   * A plain signal, not a `linkedSignal`: unlike the metric and dimension below, all three periods
   * are always valid. A shop with no sales this week still has a "this week" — it is zero.
   */
  readonly period = signal<PulsePeriod>('day');

  protected readonly periodOptions = computed(() =>
    labelledOptions(this.t, ['day', 'week', 'month'] as const, 'reports.pulse'),
  );

  // ============================================================
  // Windows
  // ============================================================

  private readonly today = computed(() => toDayNumber(this.sales().periodStarts.day));

  /** @see sellingRate — the last thirty completed days, and the thirty before them. */
  private readonly rate = computed(() => sellingRate(this.soldPoints(), this.today()));

  /**
   * Everything on the wire, summed — a shop-level reading that does not move with the selector.
   *
   * Both of its uses need "what is true of this shop", not "what is true of this week": whether it
   * has ever traded at all, and which metal it actually deals in.
   */
  private readonly lifetime = computed(() => sumTotals(this.soldPoints()));

  // ============================================================
  // Cards
  // ============================================================

  protected readonly cards = computed<SummaryCardData[]>(() => {
    const lifetime = this.lifetime();
    const added = this.addedPoints();

    return [
      // Dropped entirely before the first sale, when there is no rate yet — but never dropped for
      // the *metric*: a jeweler counting pieces still wants to know what a month weighs, so under
      // the count metric the weight tile stays and falls back to whichever metal this shop actually
      // holds.
      //
      // Gated on whether the shop has ever traded, not on anything period-scoped: these two tiles
      // measure the same thirty days at every grain, and a control that only renames their unit
      // must not make them appear and vanish.
      ...(lifetime.count === 0
        ? []
        : [this.rateCard(this.weightMetric(lifetime)), this.rateCard('count')]),
      // Dropped rather than drawn as a zero while the inventory half is still in flight — see
      // {@link addedPoints}, which is null for exactly that stretch.
      ...(added === null ? [] : [this.addedCard(added)]),
    ];
  });

  /**
   * What came into the case over the selected period.
   *
   * **No percentage on this one.** Intake is not a result, it is a decision: stock arrives when the
   * jeweler buys or the workshop delivers, so "42% below the usual Tuesday" reads as a shortfall
   * when nothing is wrong and nobody is being measured. Sales have a normal to fall short of; a
   * purchase does not.
   */
  private addedCard(points: readonly DailyPoint[]): SummaryCardData {
    const metric = this.metric();
    // Cut on the boundaries the server sent, like every period figure on the owner's panel.
    const range = pulseWindow(this.period(), this.sales().periodStarts);

    return {
      // "Eklenen has altın (Bu hafta)" — a period-scoped tile names its period in its own title, so
      // nothing under the figure has to repeat it.
      title: this.t('reports.pulse.scopedTitle', {
        title: this.t(ADDED_LABEL[metric]),
        period: this.t(`reports.pulse.${this.period()}`),
      }),
      value: valueOf(sumRange(points, range), metric),
      valueKind: valueKindOf(metric),
      icon: 'pi-plus-circle',
    };
  }

  /**
   * A rate tile: what the shop is selling per day, week or month at the moment, against the same
   * stretch before it.
   *
   * **The selector picks the unit; the window stays at {@link RATE_DAYS}.** So the percentage is
   * taken on the unscaled totals — the grain divides both sides and cancels, and computing it after
   * the scaling would only invite a rounding difference between the three grains of one
   * measurement.
   * The subtitle is what stops "Günlük hız 123 gr" being read as today: it names the window the
   * figure came out of, every time. For the same reason the title carries the grain — "Günlük hız" —
   * and never a "(Bugün)": that would claim the figure was measured today, and it was measured over
   * thirty days.
   */
  private rateCard(of: RankingMetric): SummaryCardData {
    const { current, previous, comparable } = this.rate();
    const period = this.period();
    const change = comparable ? percentChange(valueOf(current, of), valueOf(previous, of)) : null;

    return {
      title: this.t(`reports.pulse.rate.${period}`, { metric: this.t(`reports.metric.${of}`) }),
      value: rateAtGrain(current, period, of),
      // `rate`, not `count`: a thirty-day total divided by its window is almost never whole, and the
      // whole-number format printed 0.67 pieces a day as a flat "1".
      valueKind: of === 'count' ? 'rate' : 'weight',
      subtitle: this.t(`reports.pulse.rateBasis.${period}`, { days: RATE_DAYS }),
      icon: 'pi-chart-line',
      // The window rides in the label, matching the basis line below it: "önceki 30 güne göre" over
      // "Son 30 günün haftalık ortalaması" reads as one matched pair of adjacent equal windows. It
      // said "önceki döneme göre" for a while, and "dönem" is this screen's word for the day/week/
      // month selector directly above — so on the week grain the badge looked like it compared weeks,
      // when the comparison is the same fixed thirty days at every grain.
      badge: deltaBadge(change, this.t('reports.pulse.vsPreviousWindow', { days: RATE_DAYS })),
    };
  }

  /**
   * Which weight the rate pair reports: the selected metric, or — when that is the piece count —
   * whichever metal this shop actually deals in, so a silver-only jeweler is never shown a column of
   * zero grams of gold.
   */
  private weightMetric(totals: Totals): RankingMetric {
    const metric = this.metric();

    if (metric !== 'count') return metric;

    return totals.silver > totals.gold ? 'silver' : 'gold';
  }
}
