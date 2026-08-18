import type { PulseLeaderRowDto } from '@core/api/models';
import {
  addTotals,
  DailyPoint,
  DayRange,
  EMPTY,
  PulsePeriod,
  RankingMetric,
  scaleTotals,
  sumRange,
  Totals,
  valueOf,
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
 * The window the selling rate is measured over, and the length of the one it is compared against.
 *
 * Thirty days, fixed. Long enough that one wedding order does not move it, short enough to be
 * current: this shop's all-history daily average reads 137.7 g while its last thirty days read
 * 123.4, and the flattering number was the one on screen.
 *
 * Never narrowed to a young shop's age. A shorter window has to be scaled *up* to reach a month,
 * and a three-day-old shop with six sales would headline "Aylık hız 60 adet".
 * `GetTenantReportQuery.MinRecentSalesDays` floors its own window at thirty for the same reason.
 * So the divisor stays thirty, a young shop reads low, and the subtitle says which thirty days.
 *
 * The period selector changes the unit this is quoted in, never the window — see
 * {@link rateAtGrain}. A "daily rate" measured over one actual day is a rate with a sample size of
 * one, which is the noise this window exists to keep out.
 */
export const RATE_DAYS = 30;

/**
 * How many days of the rate window one grain covers. A month is {@link RATE_DAYS} rather than a
 * calendar length, because the monthly rate *is* the window total — nothing to scale or round.
 */
const GRAIN_DAYS: Record<PulsePeriod, number> = { day: 1, week: 7, month: RATE_DAYS };

/**
 * The thirty-day measurement, re-expressed per day, week or month — what a rate tile prints.
 *
 * One measurement quoted three ways, not three measurements: the same 3,629 g reads 121 g a day and
 * 847 g a week. The badge above it is unchanged either way, because the divisor cancels on both
 * sides of a percentage.
 */
export function rateAtGrain(
  current: Totals,
  period: PulsePeriod,
  metric: RankingMetric,
): number {
  return valueOf(scaleTotals(current, GRAIN_DAYS[period] / RATE_DAYS), metric);
}

/**
 * What a normal period would have come to by this point in it — the baseline a period card is
 * judged against. Null until the shop has thirty days of trading behind the period.
 *
 * **The window ends where the period starts, and never overlaps it.** Judging "this month so far"
 * against the last thirty days is circular: by the 31st those thirty days *are* this month, so a
 * month that collapsed by 80% reports +3%. Anchoring on the period start instead means the
 * baseline is always trading the card has not already counted. At day grain the two coincide, so
 * the badge there is measured against the exact figure the rate tile prints.
 *
 * Scaled by elapsed days over {@link RATE_DAYS}, not by the calendar month, which would bias every
 * February 7% high and every August 3% low on a shop that never changed its pace.
 *
 * Null rather than a number when the shop was not yet trading when the window opened: dividing by
 * a stub of empty days reported +900% on a three-day-old tenant's ordinary Tuesday. Trading *on*
 * the opening day counts — that window is thirty real days, so it is a baseline, not a stub.
 */
export function expectedForPeriod(points: readonly DailyPoint[], period: DayRange): Totals | null {
  const opened = period.from - RATE_DAYS;

  if (!points.some((point) => point.day <= opened)) return null;

  const before = sumRange(points, { from: opened, to: period.from - 1 });
  const elapsed = period.to - period.from + 1;

  return scaleTotals(before, elapsed / RATE_DAYS);
}

/**
 * The last {@link RATE_DAYS} completed days, and the {@link RATE_DAYS} before them.
 *
 * Both windows end yesterday, never today: a rate that included a half-finished day would read low
 * all morning and settle by evening, and the reader would learn the hour.
 *
 * `comparable` is what stops the badge inventing a recovery. A shop that opened five weeks ago has
 * a previous window mostly predating its first sale, and dividing by that stub reports a
 * triple-digit rise on a flat month.
 */
export function sellingRate(
  points: readonly DailyPoint[],
  today: number,
): { current: Totals; previous: Totals; comparable: boolean } {
  const previousOpened = today - RATE_DAYS * 2;

  return {
    current: sumRange(points, { from: today - RATE_DAYS, to: today - 1 }),
    previous: sumRange(points, { from: previousOpened, to: today - RATE_DAYS - 1 }),
    // `some`, not a minimum over the series: this short-circuits and assumes no ordering.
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
