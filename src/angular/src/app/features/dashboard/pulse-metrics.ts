import type { PulseLeaderRowDto } from '@core/api/models';
import {
  addTotals,
  DailyPoint,
  DayRange,
  densify,
  EMPTY,
  monthlyBuckets,
  PulsePeriod,
  RankingMetric,
  scaleTotals,
  sumRange,
  sumTotals,
  Totals,
  valueOf,
  weeklyBuckets,
} from './sales-calendar';

/**
 * The arithmetic behind the pulse strip's badges: what a normal period looks like here, what the
 * current one should have reached by now, how fast the shop is selling, and who led.
 *
 * Here rather than on the component for the reason every sibling in this folder is: everything with
 * a threshold in it is pinned by a spec instead of a TestBed. These are the figures most likely to
 * be wrong on a young tenant — the case the windows below are all shaped around — so they are
 * exactly the ones worth pinning.
 */

/**
 * How many completed periods the baseline averages over — a year in every grain, so the answer to
 * "is this a normal week" covers the same span as the answer to "is this a normal month", and every
 * season is counted once on each.
 */
const AVERAGE_PERIODS: Record<PulsePeriod, number> = { day: 365, week: 52, month: 12 };

/**
 * The window the shop's current selling rate is measured over, and the length of the one it is
 * compared against.
 *
 * Thirty days, fixed. Long enough that one wedding order does not move it, short enough to be
 * current: this shop's all-history daily average reads 137.7 g while its last thirty days read
 * 123.4, and the flattering number was the one on screen.
 *
 * **The period selector changes the unit this is quoted in, never the window it is measured over**
 * — see {@link rateAtGrain}. Measuring a "daily rate" over one actual day would be a rate with a
 * sample size of one, which is the noise these two windows exist to keep out.
 *
 * **Two windows, not one line into the future.** Fitting a trend to this series was measured and
 * refused — see the note on `todo-items.ts`. A rate beside the rate before it gives the reader the
 * direction without extrapolating anything.
 */
export const RATE_DAYS = 30;

/**
 * How many days of the rate window one grain covers. A month is {@link RATE_DAYS} here rather than
 * a calendar length, because the monthly rate *is* the window total — no scaling, nothing to round.
 */
const GRAIN_DAYS: Record<PulsePeriod, number> = { day: 1, week: 7, month: RATE_DAYS };

/**
 * The thirty-day measurement, re-expressed per day, per week or per month.
 *
 * One measurement quoted three ways, not three measurements: the same 3,629 g reads 121 g a day and
 * 847 g a week, and the comparison badge above it is unchanged because the divisor cancels on both
 * sides of the percentage. That is the whole reason the selector can drive this card at all — it is
 * changing the unit, not the evidence.
 */
export function rateAtGrain(current: Totals, period: PulsePeriod, metric: RankingMetric): number {
  return (valueOf(current, metric) * GRAIN_DAYS[period]) / RATE_DAYS;
}

/** The completed periods a baseline is averaged over, oldest first. */
function baselineBuckets(
  points: readonly DailyPoint[],
  today: number,
  period: PulsePeriod,
): Totals[] {
  const wanted = AVERAGE_PERIODS[period];

  if (period === 'day') return densify(points, { from: today - wanted, to: today - 1 });

  // One extra bucket is asked for and the last dropped: the current period is always partial, and
  // measuring "this month so far" against an average that includes this month so far is circular —
  // on the 3rd it would pull the baseline under the partial figure and report every month as above
  // average.
  const buckets =
    period === 'week'
      ? weeklyBuckets(points, today, wanted + 1)
      : monthlyBuckets(points, today, wanted + 1);

  return buckets.slice(0, -1);
}

/**
 * What a normal day, week or month looks like here — the baseline the current one is read against.
 * Null until the shop has sold anything at all.
 *
 * **Leading empty periods are dropped rather than averaged in.** A shop that opened in June has no
 * May, and dividing its takings by twelve would invent eleven months of zero and hand it a baseline
 * no month could fall short of. A closed stretch *between* trading periods still counts — that one
 * is a real quiet month, not an absence of history.
 */
export function periodAverage(
  points: readonly DailyPoint[],
  today: number,
  period: PulsePeriod,
): Totals | null {
  const buckets = baselineBuckets(points, today, period);
  const opened = buckets.findIndex((bucket) => bucket.count > 0);

  if (opened < 0) return null;

  const traded = buckets.slice(opened);

  return scaleTotals(sumTotals(traded), 1 / traded.length);
}

/**
 * The average, scaled to how much of the current period has actually elapsed — what a normal
 * shop-day-so-far would have taken by now, which is the only fair thing to hold today's figure up
 * against.
 *
 * Without the scaling the badge would be arithmetic theatre: on the 13th, thirteen days of trading
 * measured against a whole average month reports a 57% shortfall, and it would report one on the
 * 13th of every month and a recovery on the 31st. The reader would learn the date, not the trade.
 *
 * The daily card scales by one and is the honest exception: today really is still in progress, so
 * the figure under-reads until closing time and then settles — which is what a live number does.
 */
export function expectedSoFar(
  average: Totals | null,
  window: { range: DayRange; periodDays: number },
): Totals | null {
  if (average === null) return null;

  const elapsed = window.range.to - window.range.from + 1;

  return scaleTotals(average, Math.min(1, elapsed / window.periodDays));
}

/**
 * The last {@link RATE_DAYS} completed days and the {@link RATE_DAYS} before them.
 *
 * Both windows end yesterday, never today: a month's rate that included a half-finished day would
 * read low all morning and settle by evening, and the reader would learn the hour.
 *
 * **`comparable` is what stops the badge inventing a recovery.** A shop that opened five weeks ago
 * has a previous window mostly predating its first sale, and dividing by that stub reports a
 * triple-digit rise on a flat month. So the comparison is offered only once the shop was already
 * trading when the earlier window opened — the same rule {@link periodAverage} applies when it drops
 * leading empty periods rather than averaging them in.
 */
export function sellingRate(
  points: readonly DailyPoint[],
  today: number,
): { current: Totals; previous: Totals; comparable: boolean } {
  const previousOpened = today - RATE_DAYS * 2;

  return {
    current: sumRange(points, { from: today - RATE_DAYS, to: today - 1 }),
    previous: sumRange(points, { from: previousOpened, to: today - RATE_DAYS - 1 }),
    // `some`, not `Math.min(...days)`: the question is whether *any* sale predates the earlier
    // window, which short-circuits, needs no ordering assumption, and — unlike spreading a mapped
    // array into `Math.min` — has no argument-count ceiling as the series grows.
    comparable: points.some((point) => point.day <= previousOpened),
  };
}

/**
 * How a leader row is ranked: the selected metric, then the other reading to break a tie.
 *
 * Ties are not hypothetical here — a day's trading is small numbers, and two categories on four
 * pieces each is an ordinary Tuesday. Left to the metric alone the winner was whichever row the
 * server happened to list first, which is a leader chosen by nothing at all. The alternate reading
 * is already printed on the card, so breaking on it is both meaningful and legible: of two
 * four-piece categories, the one carrying more gold led.
 */
export function rankTotals(total: Totals, metric: RankingMetric): [value: number, tieBreak: number] {
  return metric === 'count'
    ? [total.count, Math.max(total.gold, total.silver)]
    : [valueOf(total, metric), total.count];
}

/** One cell of the seller × category grid, already narrowed to the selected period. */
export interface LeaderEntry {
  row: PulseLeaderRowDto;
  totals: Totals;
}

/**
 * Folds the seller × category grid along one axis and returns the heaviest row in the selected
 * metric, or null when nothing sold in the period.
 *
 * `keyOf` may return a string so a caller can fold on something other than an id — see
 * `PulseStrip.topSeller`, where a removed account leaves `sellerId` null on rows that are still
 * different people.
 */
export function pickLeader(
  entries: readonly LeaderEntry[],
  keyOf: (entry: LeaderEntry) => string | number,
  metric: RankingMetric,
): { key: PulseLeaderRowDto; total: Totals } | null {
  const folded = new Map<string | number, { key: PulseLeaderRowDto; total: Totals }>();

  for (const entry of entries) {
    const key = keyOf(entry);
    const existing = folded.get(key);

    folded.set(key, {
      key: existing?.key ?? entry.row,
      total: addTotals(existing?.total ?? EMPTY, entry.totals),
    });
  }

  let best: { key: PulseLeaderRowDto; total: Totals; rank: [number, number] } | null = null;

  for (const candidate of folded.values()) {
    const [value, tie] = rankTotals(candidate.total, metric);

    if (value <= 0) continue;

    // The incumbent carries its own rank rather than being re-ranked on every comparison.
    if (!best || value > best.rank[0] || (value === best.rank[0] && tie > best.rank[1])) {
      best = { ...candidate, rank: [value, tie] };
    }
  }

  return best;
}
