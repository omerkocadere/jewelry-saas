import { Component, computed, inject, input, LOCALE_ID, signal } from '@angular/core';
import type { SalesReportDto } from '@core/api/models';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { deltaBadge, StatCard, StatIcon, SummaryCard, SummaryCardData, UserName } from '@shared/ui';
import { CardGrid } from '../card-grid';
import { categoryLabel, metricText, sellerLabel, valueKindOf } from '../dashboard-format';
import {
  expectedSoFar,
  LeaderEntry,
  periodAverage,
  pickLeader,
  RATE_DAYS,
  rateAtGrain,
  sellingRate,
} from '../pulse-metrics';
import {
  DailyPoint,
  measuresOf,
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
 * The metric's slot in the `reports.{sold,added}{Gold,Silver,Count}` label pairs.
 *
 * **A weight card must name the weight it means.** "Satılan: 17,02" was read against the product
 * list's *tartı* column — where the same four bracelets add up to 22,72 — and the reader was right
 * to: nothing on the card said the figure was has. The gold labels are the ones the twelve-month
 * cards below already use, so the two rows now say the same words for the same quantity.
 */
const METRIC_LABEL: Record<RankingMetric, string> = { gold: 'Gold', silver: 'Silver', count: 'Count' };

/** A leader card's answer: who or what, and how much they moved. Null when nothing sold. */
interface Leader {
  label: string;
  /** Only ever set on the seller card — a category cannot resign. */
  isDeleted: boolean;
  /** The selected metric, with its unit spelled out — "786,01 gr", never a bare number. */
  quantity: string;
  /**
   * The same row in the *other* unit, muted beneath the headline.
   *
   * "En çok satan" reads as "sold the most" in Turkish, and a Turkish reader hears units — so a
   * grams figure sitting alone under that title is read as a piece count. Rather than give the card
   * its own unit selector (a third control, and one that could disagree with the metric every other
   * figure on the page follows), it simply prints both. Empty when the second reading would be zero.
   */
  alternate: string;
}

/**
 * The operational half of the dashboard: what happened today, this week, or this month, and whether
 * that is better or worse than the period before it.
 *
 * **Rendered above the twelve-month section and outside its `isCollecting` gate.** That gate exists
 * because a trend line and a year-over-year percentage are lies under ten sales — but "we sold four
 * pieces today, two more than yesterday" is true on a shop's first week, and it is the only thing on
 * this page a brand-new tenant could read at all.
 *
 * **Everything here is arithmetic on data already in hand.** The daily series, the leaders and the
 * period boundaries all ride the two responses the dashboard already fetches, so switching period
 * issues no request — the same property the metric and dimension selectors below already have.
 */
@Component({
  selector: 'app-pulse-strip',
  // A component host has no display of its own, and a vertical margin on an inline box is dropped —
  // so as a direct child of the panel's `space-y-4` this section rendered flush against the cards
  // below it, with the margin computed and silently ignored. Every neighbour that looks fine is
  // simply blockified by a flex or grid parent. Set here rather than at the call site: this is a
  // page section wherever it is placed, and the next consumer should not have to rediscover why.
  host: { class: 'block' },
  imports: [SelectorField, SummaryCard, StatCard, StatIcon, UserName, CardGrid],
  templateUrl: './pulse-strip.html',
})
export class PulseStrip {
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

  private readonly lookup = inject(LookupData);
  private readonly locale = inject(LOCALE_ID);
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

  /**
   * Cut on the boundaries the server sent, never on ones computed here — the leader rows below were
   * grouped against those same dates, and a card whose total disagreed with its own leader would be
   * the first thing a reader noticed.
   */
  private readonly window = computed(() => pulseWindow(this.period(), this.sales().periodStarts));

  private readonly today = computed(() => toDayNumber(this.sales().periodStarts.day));

  /** @see periodAverage — the baseline this period's figure is read against. */
  private readonly average = computed(() =>
    periodAverage(this.soldPoints(), this.today(), this.period()),
  );

  /** @see expectedSoFar — that baseline, scaled to the elapsed share of the current period. */
  private readonly expected = computed(() => expectedSoFar(this.average(), this.window()));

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
    const { range } = this.window();
    const metric = this.metric();
    const vsAverage = this.t('reports.pulse.vsAverage');

    const card = (
      title: string,
      points: readonly DailyPoint[],
      icon: string,
      iconColor: SummaryCardData['iconColor'],
      /** Whether this figure has a normal to be judged against — see the intake card's own note. */
      compare: boolean,
    ): SummaryCardData => {
      const value = valueOf(sumRange(points, range), metric);
      const expected = compare ? this.expected() : null;
      const change =
        expected === null ? null : percentChange(value, valueOf(expected, metric));

      return {
        // The period rides in the title, so nothing under the figure repeats it. It used to sit in
        // the subtitle, where the intake card — which never carries a percentage — printed "Bu
        // hafta" directly beneath a title that now already says so.
        title: this.scoped(title),
        value,
        valueKind: valueKindOf(metric),
        icon,
        iconColor,
        badge: deltaBadge(change, vsAverage),
      };
    };

    const named = METRIC_LABEL[metric];
    const lifetime = this.lifetime();
    const added = this.addedPoints();

    return [
      // Leftmost, ahead of the figures they explain: "37 gr" means nothing until you know whether a
      // normal month here is 300 or 3000. Dropped entirely before the first sale, when there is no
      // rate yet — but never dropped for the *metric*: a jeweler counting pieces still wants to know
      // what a month weighs, so under the count metric the weight tile stays and falls back to
      // whichever metal this shop actually holds.
      //
      // Gated on whether the shop has ever traded, not on `average`: that baseline is period-scoped,
      // so a three-week-old shop has one at day grain and none at week grain, while these two tiles
      // measure the same thirty days at every grain. Reading them off the baseline made them appear
      // and vanish on a control that only renames their unit.
      ...(lifetime.count === 0
        ? []
        : [this.rateCard(this.weightMetric(lifetime)), this.rateCard('count')]),
      card(this.t(`reports.sold${named}`), this.soldPoints(), 'pi-shopping-cart', 'primary', true),
      // Dropped rather than drawn as a zero while the inventory half is still in flight — see
      // {@link addedPoints}, which is null for exactly that stretch.
      //
      // **No percentage on this one.** Intake is not a result, it is a decision: stock arrives when
      // the jeweler buys or the workshop delivers, so "42% below the usual Tuesday" reads as a
      // shortfall when nothing is wrong and nobody is being measured. Sales have a normal to fall
      // short of; a purchase does not.
      ...(added === null
        ? []
        : [card(this.t(`reports.added${named}`), added, 'pi-plus-circle', 'info', false)]),
    ];
  });

  /**
   * A rate tile: what the shop is selling per day, week or month at the moment, against the same
   * stretch before it. `category-*` accents, per the design system's own rule — these are two tiles
   * among six reporting a quantity, not a warning or a success.
   *
   * **The selector picks the unit; the window stays at {@link RATE_DAYS}.** So the percentage is
   * taken on the unscaled totals — the grain divides both sides and cancels, and computing it after
   * the scaling would only invite a rounding difference between the three grains of one measurement.
   * The subtitle is what stops "Günlük hız 123 gr" being read as today: it names the window the
   * figure came out of, every time.
   *
   * A method rather than a closure inside {@link cards}, where its sibling `card` lives: that one
   * closes over the window and the metric, this one captures nothing. Inside the computed it also
   * shadowed the `rate` signal it reads, so `rate(…)` and `this.rate()` meant different things two
   * lines apart.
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
      iconColor: of === 'count' ? 'cyan' : 'indigo',
      // The window rides in the label, matching the basis line below it: "önceki 30 güne göre" over
      // "Son 30 günün haftalık ortalaması" reads as one matched pair of adjacent equal windows. It
      // said "önceki döneme göre" for a while, and "dönem" is this screen's word for the day/week/
      // month selector directly above — so on the week grain the badge looked like it compared weeks,
      // when the comparison is the same fixed thirty days at every grain.
      badge: deltaBadge(change, this.t('reports.pulse.vsPreviousWindow', { days: RATE_DAYS })),
    };
  }

  /**
   * "Satılan has altın (Bu hafta)" — a period-scoped tile names its period in its own title.
   *
   * Not on the two rate tiles: "(Bugün)" claims the figure was measured today, and theirs was
   * measured over thirty days. Those carry the grain in the title instead — "Günlük hız" — and name
   * the window they came out of underneath.
   */
  private scoped(title: string): string {
    return this.t('reports.pulse.scopedTitle', {
      title,
      period: this.t(`reports.pulse.${this.period()}`),
    });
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

  // ============================================================
  // Leaders
  // ============================================================

  /** This period's slice of each seller × category row, in the units this folder adds up. */
  private readonly leaderRows = computed<LeaderEntry[]>(() => {
    const period = this.period();

    return this.sales().leaders.map((row) => ({
      row,
      totals: measuresOf(period === 'day' ? row.day : period === 'week' ? row.week : row.month),
    }));
  });

  /**
   * The two leader tiles, each carrying the wording, icon and accent it renders under.
   *
   * One array rather than three `$index === 0 ? … : …` branches in the template — the title, the
   * icon and the colour all keyed off the same index in separate places, and the titles now take
   * the period too, which would have made it four.
   */
  protected readonly leaders = computed(() => [
    {
      title: this.scoped(this.t('reports.pulse.topSeller')),
      icon: 'pi-user',
      color: 'success' as const,
      leader: this.topSeller(),
    },
    {
      title: this.scoped(this.t('reports.pulse.topCategory')),
      icon: 'pi-tag',
      color: 'help' as const,
      leader: this.topCategory(),
    },
  ]);

  private readonly topSeller = computed<Leader | null>(() => {
    // Keyed on id where there is one: `sellerName` is a snapshot taken at sale time, so a seller
    // renamed mid-month arrives as two rows — the same fold `SalesWindow` does on the monthly side.
    //
    // **And on the name where there is not, rather than on a shared `-1`.** Deleting a user is a
    // hard delete (`UserManagerService.DeleteAsync`) against a `SetNull` FK, so every sale a
    // departed employee ever made keeps its snapshot name and loses its id. Folding those onto one
    // key summed two different people's months into one total and labelled it with whichever row
    // the server happened to list first — a figure no employee earned, which could then outrank the
    // shop's actual leader. The server's own grouping is `{SoldByUserId, SellerName}` for exactly
    // this reason; this now folds on the same pair.
    const best = this.pickBest((entry) => entry.row.sellerId ?? `name:${entry.row.sellerName}`);

    if (!best) return null;

    return {
      label: sellerLabel(this.t, best.key.sellerName),
      // The leader rows carry no deleted flag; the seller series on the same response does, so the
      // marker is looked up there rather than widening the wire format for one icon.
      isDeleted: this.sales().bySeller.some((s) => s.id === best.key.sellerId && s.isDeleted),
      ...this.readings(best.total),
    };
  });

  private readonly topCategory = computed<Leader | null>(() => {
    const best = this.pickBest((entry) => entry.row.categoryId);

    if (!best) return null;

    return {
      // The leader rows carry no category code, so the raw id stands in until the lookup loads.
      label: categoryLabel(this.lookup, best.key.categoryId, String(best.key.categoryId)),
      isDeleted: false,
      ...this.readings(best.total),
    };
  });

  /** @see pickLeader — the fold and the tie-break, against this strip's current rows and metric. */
  private pickBest(keyOf: (entry: LeaderEntry) => string | number) {
    return pickLeader(this.leaderRows(), keyOf, this.metric());
  }

  /**
   * The leader's figure in the selected metric, and the same row in the other unit beneath it.
   *
   * Both carry their unit. A bare "786,01" under a heading that reads "sold the most" is taken for a
   * piece count by every Turkish reader, and the number that would actually answer that — 61 — is
   * an order of magnitude away.
   */
  private readings(total: Totals): { quantity: string; alternate: string } {
    const metric = this.metric();
    const text = (of: RankingMetric) => metricText(this.t, this.locale, total, of);

    if (metric !== 'count') return { quantity: text(metric), alternate: text('count') };

    // A fixed-price shop has no weight to show, so the second line is dropped rather than zeroed.
    const heavier = total.silver > total.gold ? 'silver' : 'gold';

    return {
      quantity: text('count'),
      alternate: total[heavier] > 0 ? text(heavier) : '',
    };
  }
}
