import type { PeriodBreakdownRowDto, SalesMonthDto, SalesPeriodStartsDto } from '@core/api/models';
import { expectedForPeriod, RATE_DAYS } from './pulse-metrics';
import {
  DailyPoint,
  DayRange,
  densify,
  measuresOf,
  percentChange,
  PeriodMetric,
  PulsePeriod,
  pulseWindow,
  startOfMonth,
  startOfWeek,
  sumRange,
  toDayNumber,
  Totals,
} from './sales-calendar';

/**
 * The arithmetic behind the period report: what the selected period is set beside, the buckets its
 * chart draws, and the order its breakdown lists come in.
 *
 * Here rather than on the components for the reason every sibling in this folder is: the rules —
 * where "the same point last month" stops, which rows a period keeps — are pinned by a spec instead
 * of a TestBed. Free of `t` and the locale; `dashboard-format.ts` is the layer that names things.
 */

/** Which earlier stretch a figure is set beside — also its key under `reports.period.row`. */
export type ReferenceKey =
  'yesterday' | 'sameWeekday' | 'lastWeekToDate' | 'lastWeek' | 'lastMonthToDate' | 'lastMonth';

/** Which line of the period table a reading is — also its key under `reports.period.row`. */
export type PeriodRowKey = 'current' | ReferenceKey | 'normal';

/** One line of the period table: a stretch of days and what it sold. */
export interface PeriodRow {
  key: PeriodRowKey;
  /**
   * The days the line covers, both ends inclusive — the same day twice for a line that is one day,
   * and its first day is what lets `sameWeekday` be printed as "Geçen Perşembe". On `normal`, the
   * thirty days the pace was measured over — not days the line claims to total.
   */
  range: DayRange;
  /** Null only on `normal`, until the tenant has thirty days of trading behind the period. */
  totals: Totals | null;
}

/**
 * The two earlier stretches the selected period is read against, nearest first — the middle lines
 * of {@link periodRows}, already in its shape.
 *
 * **A day is set beside whole days; a week and a month beside the same point in the one before.**
 * Today against yesterday is the comparison a jeweler makes aloud, and today against the same weekday
 * last week is the one that survives a Sunday. A week or a month in progress is different: against
 * the *whole* previous one it reads behind until its last day, so the first reference stops where
 * this one has got to — Thursday against last week's Monday-to-Thursday — and the second gives the
 * whole of it, as the figure there is still to reach.
 *
 * Cut on the boundaries the server sent, like every other period figure on the page.
 */
export function periodReferences(
  points: readonly DailyPoint[],
  period: PulsePeriod,
  starts: SalesPeriodStartsDto,
): [PeriodRow, PeriodRow] {
  const today = toDayNumber(starts.day);

  const reference = (key: ReferenceKey, from: number, to: number): PeriodRow => {
    const range = { from, to };

    return { key, range, totals: sumRange(points, range) };
  };

  if (period === 'day') {
    return [
      reference('yesterday', today - 1, today - 1),
      reference('sameWeekday', today - 7, today - 7),
    ];
  }

  if (period === 'week') {
    const lastWeek = toDayNumber(starts.week) - 7;

    return [
      reference('lastWeekToDate', lastWeek, today - 7),
      reference('lastWeek', lastWeek, lastWeek + 6),
    ];
  }

  const monthStart = toDayNumber(starts.month);
  const lastMonthEnd = monthStart - 1;
  const lastMonth = startOfMonth(lastMonthEnd);

  return [
    // Clamped to the month's own last day: on the 31st, a thirty-day month has no 31st to stop at,
    // and running on would count this month's opening days into the one it is compared against.
    reference(
      'lastMonthToDate',
      lastMonth,
      Math.min(lastMonth + (today - monthStart), lastMonthEnd),
    ),
    reference('lastMonth', lastMonth, lastMonthEnd),
  ];
}

/**
 * The period table, top to bottom: the period so far, the two earlier stretches a jeweler would name
 * aloud, and what this tenant's own pace would have come to over the same number of days.
 *
 * **Four lines of one measure each, so no change is ever a bare claim.** A percentage says something
 * about two figures, and the screen this replaced printed it without one of them — "-%90" against a
 * pace it did not show, beside "-%57" against a different one. Set out as lines, every figure is
 * beside the thing it is compared with ({@link changeAgainst} then says by how much), and a stretch
 * that sold nothing reads as nought rather than as a missing row: an empty Tuesday is the answer to
 * "how did last Tuesday go".
 *
 * Every line is a fold over the one daily series, so they cannot disagree about a day they share.
 *
 * @see periodReferences — the two middle lines.
 * @see expectedForPeriod — the last one, and why it is null on a young tenant.
 */
export function periodRows(
  points: readonly DailyPoint[],
  period: PulsePeriod,
  starts: SalesPeriodStartsDto,
): PeriodRow[] {
  const window = pulseWindow(period, starts);

  return [
    { key: 'current', range: window, totals: sumRange(points, window) },
    ...periodReferences(points, period, starts),
    {
      key: 'normal',
      range: { from: window.from - RATE_DAYS, to: window.from - 1 },
      totals: expectedForPeriod(points, window),
    },
  ];
}

/**
 * How the period so far stands against one line of its table, in one metric — a percentage, or null
 * where there is nothing to measure against.
 *
 * Null against a line that sold nothing (a rise from nought is not "+100%", it is a first sale, and the
 * nought printed on that line says so), against a pace not yet known, and against the period itself.
 *
 * **Always printed under the figure it was measured against.** The card this table replaced printed
 * four of these around one headline, each against a baseline the screen did not show, and the reader
 * could not tell which thirty days "-%57" meant. A percentage here has its other half directly above it.
 */
export function changeAgainst(
  current: Totals,
  line: PeriodRow,
  metric: PeriodMetric,
): number | null {
  if (line.key === 'current' || line.totals === null) return null;

  return percentChange(current[metric], line.totals[metric]);
}

/**
 * Whether a line's percentage is of a stretch still short of the one it is set beside — in which case
 * trailing it is not a verdict (`DASHBOARD-THRESHOLDS.md` #15), only leading it is.
 *
 * **Everything, while the day being read is still open.** Sales only accumulate: eleven in the
 * morning is not a bad day, and this week on its Tuesday is not a bad week.
 *
 * **And once the day has ended, only a part set beside a whole.** Read as of a Thursday that is over,
 * four days against last week's same four is a fair fight, and so is four days against four days of
 * normal pace. Four days against all seven of last week is not: that line reads behind until Sunday
 * whatever the tenant did — so it stays spared until the period is as long as the one beside it.
 *
 * @param live The report is read as it stands now, not as of a day that has ended.
 */
export function comparedWhileRunning(current: PeriodRow, line: PeriodRow, live: boolean): boolean {
  if (live) return true;

  const days = (row: PeriodRow) => row.range.to - row.range.from + 1;

  return (line.key === 'lastWeek' || line.key === 'lastMonth') && days(current) < days(line);
}

/**
 * How the normal pace itself has moved: the thirty days it was measured over against the thirty
 * before them, in one metric — or null where there is no earlier window to set it beside.
 *
 * **A fact about the last line of the table, not about the period.** "Today is 90% under a normal
 * day" and "a normal day is 57% under what it was" are two different findings, and printed as two
 * loose percentages they read as one figure that disagrees with itself. This one is printed on the
 * line it describes.
 *
 * At day grain, read live, it is the rate tile's own badge: the same two windows, both ending
 * yesterday.
 *
 * Null until the tenant was trading when the earlier window opened — the guard `sellingRate` applies,
 * for its reason: dividing by a stub of empty days reports a triple-digit rise on a flat month.
 */
export function paceTrend(
  points: readonly DailyPoint[],
  normal: PeriodRow,
  metric: PeriodMetric,
): number | null {
  if (normal.totals === null) return null;

  const before = { from: normal.range.from - RATE_DAYS, to: normal.range.from - 1 };

  if (!points.some((point) => point.day <= before.from)) return null;

  return percentChange(sumRange(points, normal.range)[metric], sumRange(points, before)[metric]);
}

/** This week and the one before it, both Monday to Sunday and index-aligned. */
export interface WeekPair {
  /** This week's seven days, Monday first. */
  days: number[];
  /** Zero-filled, including the days of this week that have not happened yet. */
  current: DailyPoint[];
  /** The same weekday a week earlier at each index. */
  previous: DailyPoint[];
}

/**
 * The day chart's two series: this week day by day, with last week behind it.
 *
 * One picture answers all three of "how is today going" — against yesterday (the bar beside it),
 * against the rest of this week (the row), against the same day last week (the bar behind it).
 */
export function weekPair(points: readonly DailyPoint[], today: number): WeekPair {
  const monday = startOfWeek(today);
  const current = densify(points, { from: monday, to: monday + 6 });

  return {
    days: current.map((point) => point.day),
    current,
    previous: densify(points, { from: monday - 7, to: monday - 1 }),
  };
}

/** The last few months and the same months a year earlier, index-aligned. */
export interface MonthPairs {
  current: SalesMonthDto[];
  yearBefore: SalesMonthDto[];
}

/**
 * The month chart's two series, read off the report's 24 monthly buckets.
 *
 * A year earlier rather than the months just before: jewelry is seasonal, so this August belongs
 * beside last August — the same pairing the twelve-month trend makes.
 */
export function monthPairs(monthly: readonly SalesMonthDto[], months: number): MonthPairs {
  return {
    current: monthly.slice(-months),
    yearBefore: monthly.slice(-months - 12, -12),
  };
}

/** One row of a breakdown list, narrowed to the selected period. */
export interface BreakdownLine {
  row: PeriodBreakdownRowDto;
  totals: Totals;
  /** This row's part of what the period sold for, 0–100. */
  share: number;
}

/**
 * A breakdown list for one period: the rows that sold in it, by what they sold for, each with its
 * share of the money.
 *
 * **By revenue, and nothing else.** The rows are in two metals and none — a gold bracelet, a silver
 * chain, a watch — and what they sold for is the one measure all of them share.
 *
 * **A row that sold nothing in the period is dropped** — the server sends every row that traded in
 * any of the three, so a category sold last week and not today would otherwise sit on today's list
 * as a line of zeros. A row that sold for nothing in the report's currency stays, with no share to
 * its name: it was sold, and saying so is the point of the list.
 *
 * **A tie breaks on the piece count.** Ties are not hypothetical — a day's trading is small
 * numbers — and left to revenue alone the winner was whichever row the server happened to list
 * first, an order chosen by nothing at all. The count is already printed on the row, so of two rows
 * that took the same money the one that sold more pieces comes first; and it is the whole order of
 * a period sold in another currency, where every row's revenue is nought.
 */
export function rankBreakdown(
  rows: readonly PeriodBreakdownRowDto[],
  period: PulsePeriod,
): BreakdownLine[] {
  const ranked = rows
    .map((row) => ({ row, totals: measuresOf(row[period]) }))
    .filter((line) => line.totals.count > 0)
    .sort((a, b) => b.totals.revenue - a.totals.revenue || b.totals.count - a.totals.count);

  const whole = ranked.reduce((sum, line) => sum + line.totals.revenue, 0);

  return ranked.map(({ row, totals }) => ({
    row,
    totals,
    share: whole === 0 ? 0 : (totals.revenue / whole) * 100,
  }));
}
