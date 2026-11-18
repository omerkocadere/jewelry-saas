import {
  DailyPoint,
  DayRange,
  PulsePeriod,
  RankingMetric,
  scaleTotals,
  sumRange,
  Totals,
} from './sales-calendar';

/**
 * The arithmetic behind the pulse strip's badges: what a normal period looks like here, what the
 * current one should have reached by now, and how fast the tenant is selling.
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
 * current: this tenant's all-history daily average reads 137.7 g while its last thirty days read
 * 123.4, and the flattering number was the one on screen.
 *
 * Never narrowed to a young tenant's age. A shorter window has to be scaled *up* to reach a month,
 * and a three-day-old tenant with six sales would headline "Aylık hız 60 adet".
 * `GetTenantReportQuery.MinRecentSalesDays` floors its own window at thirty for the same reason.
 * So the divisor stays thirty, a young tenant reads low, and the subtitle says which thirty days.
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
export function rateAtGrain(current: Totals, period: PulsePeriod, metric: RankingMetric): number {
  return scaleTotals(current, GRAIN_DAYS[period] / RATE_DAYS)[metric];
}

/**
 * What a normal period would have come to by this point in it — the baseline a period card is
 * judged against. Null until the tenant has thirty days of trading behind the period.
 *
 * **The window ends where the period starts, and never overlaps it.** Judging "this month so far"
 * against the last thirty days is circular: by the 31st those thirty days *are* this month, so a
 * month that collapsed by 80% reports +3%. Anchoring on the period start instead means the
 * baseline is always trading the card has not already counted. At day grain the two coincide, so
 * the badge there is measured against the exact figure the rate tile prints.
 *
 * Scaled by elapsed days over {@link RATE_DAYS}, not by the calendar month, which would bias every
 * February 7% high and every August 3% low on a tenant that never changed its pace.
 *
 * Null rather than a number when the tenant was not yet trading when the window opened: dividing by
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
 * `comparable` is what stops the badge inventing a recovery. A tenant that opened five weeks ago has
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
