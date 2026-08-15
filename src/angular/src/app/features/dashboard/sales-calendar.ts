import type {
  InventoryDayDto,
  SalesDayDto,
  SalesHourDto,
  SalesPeriodStartsDto,
} from '@core/api/models';

/**
 * The three quantities the whole sales section switches between.
 *
 * Declared here, in the pure layer, rather than on the table that renders it: `valueOf` below,
 * `pulse-metrics.ts` and `stock-shares.ts` all speak in this vocabulary, and all three were reaching
 * up into a *component* file for the type. That import runs the wrong way and is one re-export away
 * from a cycle — the first time `ranking-table.ts` needs anything from here, it closes.
 */
export type RankingMetric = 'count' | 'gold' | 'silver';

/**
 * Everything the dashboard derives from the server's two sparse daily series.
 *
 * **The dates are UTC and are handled as day numbers, never as `Date` objects in local time.** The
 * server buckets on UTC calendar days — measured over the live data, a jeweler's trading hours put
 * every sale inside one UTC day, so this agrees with the reader's calendar — but the moment an ISO
 * date-only string is read back with `getDate()` instead of `getUTCDate()`, every timezone west of
 * Greenwich shifts the whole series one day earlier. Parsing to an integer count of days since the
 * epoch removes the question entirely: no clock, no offset, no daylight saving.
 */

const DAY_MS = 86_400_000;

/** Which of the three pulse windows the strip is showing. */
export type PulsePeriod = 'day' | 'week' | 'month';

/** One day of either series, reduced to numbers this module can add up. */
export interface DailyPoint {
  /** Whole days since the epoch, UTC. */
  day: number;
  count: number;
  gold: number;
  silver: number;
}

/** An inclusive range of day numbers. */
export interface DayRange {
  from: number;
  to: number;
}

export interface Totals {
  count: number;
  gold: number;
  silver: number;
}

/**
 * A zero reading. Only ever spread or used as a reduce seed — nothing here mutates it, and
 * {@link addInto} is deliberately not exported so nothing outside can.
 */
export const EMPTY: Totals = { count: 0, gold: 0, silver: 0 };

/**
 * The three measures, added. One definition rather than the seven hand-written copies this had
 * grown: a fourth measure is then one edit, not a search for every place that spelled the sum out.
 */
export function addTotals(a: Totals, b: Totals): Totals {
  return { count: a.count + b.count, gold: a.gold + b.gold, silver: a.silver + b.silver };
}

/**
 * Every reading in a list, added — the fold {@link addTotals} is almost always reached through.
 *
 * Here for the same reason `addTotals` is: three call sites had each written
 * `reduce<Totals>((sum, x) => addTotals(sum, x), EMPTY)` and imported `EMPTY` solely to seed it.
 */
export function sumTotals(readings: readonly Totals[]): Totals {
  const total = { ...EMPTY };

  for (const reading of readings) addInto(total, reading);

  return total;
}

/**
 * The three measures, scaled by one factor — an average, or a share of a period.
 *
 * The other half of the algebra `addTotals` opens. Without it the scalar map was spelled out twice
 * with different operators (`/ traded.length` in one place, `* share` in the other), so a fourth
 * measure was three edits and a grep for one copy would not find the other.
 */
export function scaleTotals(totals: Totals, factor: number): Totals {
  return { count: totals.count * factor, gold: totals.gold * factor, silver: totals.silver * factor };
}

/** The same sum in place, for the bucket loops that would otherwise reallocate once per point. */
function addInto(slot: Totals, point: Totals): void {
  slot.count += point.count;
  slot.gold += point.gold;
  slot.silver += point.silver;
}

/**
 * How every sales aggregate arrives on the wire — the server's names for the same three measures.
 *
 * Shared by the daily, hourly and leader rows, so the one place that translates those names into
 * {@link Totals} is {@link measuresOf} and not each caller.
 */
export interface SalesMeasures {
  saleCount: number;
  pureGoldGrams: number;
  pureSilverGrams: number;
}

/** A wire row as a reading this module can add up. */
export function measuresOf(row: SalesMeasures): Totals {
  return { count: row.saleCount, gold: row.pureGoldGrams, silver: row.pureSilverGrams };
}

/** `"2026-08-13"` → whole days since the epoch. ISO date-only strings parse as UTC midnight by spec. */
export function toDayNumber(isoDate: string): number {
  return Math.round(Date.parse(isoDate) / DAY_MS);
}

/** The inverse, for labelling an axis or a record. Returns a UTC-midnight instant. */
export function toDate(day: number): Date {
  return new Date(day * DAY_MS);
}

/** Monday = 0 … Sunday = 6. ISO weeks, so Sunday closes a week rather than opening one. */
export function weekdayIndex(day: number): number {
  return (toDate(day).getUTCDay() + 6) % 7;
}

/** The Monday of the week containing `day`. */
export function startOfWeek(day: number): number {
  return day - weekdayIndex(day);
}

/** The first of the month containing `day`. */
export function startOfMonth(day: number): number {
  const date = toDate(day);

  return Math.round(Date.UTC(date.getUTCFullYear(), date.getUTCMonth(), 1) / DAY_MS);
}

export function salesPoints(days: readonly SalesDayDto[]): DailyPoint[] {
  return days.map((d) => ({ day: toDayNumber(d.date), ...measuresOf(d) }));
}

export function intakePoints(days: readonly InventoryDayDto[]): DailyPoint[] {
  return days.map((d) => ({
    day: toDayNumber(d.date),
    count: d.productCount,
    gold: d.pureGoldGrams,
    silver: d.pureSilverGrams,
  }));
}

/** Reads one metric off a point, so callers switch measure without branching at every use. */
export function valueOf(point: Totals | DailyPoint, metric: RankingMetric): number {
  return metric === 'count' ? point.count : metric === 'gold' ? point.gold : point.silver;
}

export function sumRange(points: readonly DailyPoint[], range: DayRange): Totals {
  return points.reduce<Totals>(
    (total, point) =>
      point.day < range.from || point.day > range.to ? total : addTotals(total, point),
    EMPTY,
  );
}

/**
 * The window a pulse card covers, and how many days the period will hold once it closes.
 *
 * **The second number is what lets a half-finished period be judged fairly.** Thirteen days into a
 * month, "this month" is thirteen days of trading; measured against a whole average month it would
 * report a shortfall on the 13th and a recovery on the 31st, every month, forever. The baseline is
 * scaled by the elapsed share instead — see `PulseStrip.expected`.
 *
 * @param starts The three boundaries as the server cut them (`SalesReportDto.periodStarts`), so the
 * totals here and the leaders on the same response cannot disagree about where today began.
 */
export function pulseWindow(
  period: PulsePeriod,
  starts: SalesPeriodStartsDto,
): { range: DayRange; periodDays: number } {
  const today = toDayNumber(starts.day);

  if (period === 'day') return { range: { from: today, to: today }, periodDays: 1 };

  if (period === 'week') {
    return { range: { from: toDayNumber(starts.week), to: today }, periodDays: 7 };
  }

  const from = toDayNumber(starts.month);

  return { range: { from, to: today }, periodDays: daysInMonth(from) };
}

/**
 * How many days the month containing `monthStart` holds — 28 through 31, leap years included.
 *
 * Day zero of the *next* month is the last day of this one, which is how `Date` is asked for a
 * month's length without a table of them or a leap-year rule of our own.
 */
export function daysInMonth(monthStart: number): number {
  const date = toDate(monthStart);

  return new Date(Date.UTC(date.getUTCFullYear(), date.getUTCMonth() + 1, 0)).getUTCDate();
}

/**
 * Growth from `before` to `current`, or null when there is nothing to compare against.
 *
 * Null rather than a number, because a jump from zero is not "+100%" — it is a first week, and the
 * caller shows a plain subtitle instead of a badge.
 */
export function percentChange(current: number, before: number): number | null {
  return before === 0 ? null : ((current - before) / before) * 100;
}

/** Zero-fills a sparse series across every day in `range`, oldest first. */
export function densify(points: readonly DailyPoint[], range: DayRange): DailyPoint[] {
  const byDay = new Map(points.map((p) => [p.day, p]));
  const length = Math.max(0, range.to - range.from + 1);

  return Array.from({ length }, (_, index) => {
    const day = range.from + index;

    return byDay.get(day) ?? { day, ...EMPTY };
  });
}

/** One bucket of a rolled-up series — a week here, but the shape is grain-agnostic. */
export interface Bucket extends Totals {
  /** First day of the bucket, for labelling. */
  start: number;
}

/**
 * Folds a daily series into the given buckets, oldest first, zero-filled.
 *
 * Zero-filled rather than sparse because a gap in a trend line is a lie: a period with no sales is a
 * point on the baseline, not a segment drawn straight over it as if the shop had been closed. Points
 * whose bucket is not in `starts` fall outside the window and are dropped rather than folded into
 * the nearest edge.
 *
 * The grain is entirely in the two arguments — the boundaries to fill and the function that maps a
 * day to its own — so a week and a month roll up through the same code instead of two copies of it.
 */
function rollUp(
  points: readonly DailyPoint[],
  starts: readonly number[],
  startOf: (day: number) => number,
): Bucket[] {
  const buckets = new Map<number, Bucket>(starts.map((start) => [start, { start, ...EMPTY }]));

  for (const point of points) {
    const bucket = buckets.get(startOf(point.day));

    if (bucket) addInto(bucket, point);
  }

  return [...buckets.values()];
}

/** The last `weeks` ISO weeks, oldest first, zero-filled — including the current partial one. */
export function weeklyBuckets(
  points: readonly DailyPoint[],
  today: number,
  weeks: number,
): Bucket[] {
  const oldest = startOfWeek(today) - (weeks - 1) * 7;

  return rollUp(
    points,
    Array.from({ length: weeks }, (_, index) => oldest + index * 7),
    startOfWeek,
  );
}

/**
 * The last `months` calendar months, oldest first, zero-filled — including the current partial one.
 *
 * Walked on the calendar rather than by subtracting a fixed span, so February and a year boundary
 * come out right.
 */
export function monthlyBuckets(
  points: readonly DailyPoint[],
  today: number,
  months: number,
): Bucket[] {
  const date = toDate(today);

  return rollUp(
    points,
    Array.from({ length: months }, (_, index) =>
      Math.round(
        Date.UTC(date.getUTCFullYear(), date.getUTCMonth() - (months - 1 - index), 1) / DAY_MS,
      ),
    ),
    startOfMonth,
  );
}

/** Totals per weekday, Monday first. Seven entries, always. */
export function weekdayBuckets(points: readonly DailyPoint[], range: DayRange): Totals[] {
  const week: Totals[] = Array.from({ length: 7 }, () => ({ ...EMPTY }));

  for (const point of points) {
    if (point.day < range.from || point.day > range.to) continue;

    addInto(week[weekdayIndex(point.day)], point);
  }

  return week;
}

/** A year of days laid out as a calendar: seven weekday rows across a run of week columns. */
export interface CalendarGrid {
  /** Monday of each column, oldest first. */
  weekStarts: number[];
  /** `rows[weekday][week]` — Monday first, aligned with {@link weekStarts}. */
  rows: DailyPoint[][];
}

/**
 * Lays a daily series out as `days` columns of seven, ending with the week containing `today`.
 *
 * Squared off to whole weeks at both ends so every column holds seven cells: the oldest week is
 * carried back to its Monday and the newest runs to its Sunday. Days outside the data — the tail of
 * the current week, or the head of the first one — come back as zeros, which is what the calendar
 * should show anyway: nothing sold, because nothing had happened yet.
 */
export function calendarGrid(
  points: readonly DailyPoint[],
  today: number,
  days: number,
): CalendarGrid {
  const lastMonday = startOfWeek(today);
  const firstMonday = startOfWeek(today - days + 1);
  const weekCount = (lastMonday - firstMonday) / 7 + 1;

  const dense = densify(points, { from: firstMonday, to: lastMonday + 6 });
  const weekStarts = Array.from({ length: weekCount }, (_, index) => firstMonday + index * 7);

  return {
    weekStarts,
    // `dense` runs Monday-to-Sunday within each week, so every 7th entry from a given offset is the
    // same weekday — the row is a stride, not a filter.
    rows: Array.from({ length: 7 }, (_, weekday) =>
      Array.from({ length: weekCount }, (_, week) => dense[week * 7 + weekday]),
    ),
  };
}

/**
 * The offset that applied to most of a window, in minutes behind UTC — `getTimezoneOffset`'s sign.
 *
 * **Not today's offset, which is what {@link localHours} used to be handed.** In a zone that
 * observes DST, a 90-day window straddles a transition twice a year, and today's offset is then the
 * *minority* one: opening the page on 10 April, 78 of the last 90 days were UTC+1 and only 12 were
 * UTC+2 — so shifting the whole window by today's +2 misattributes 78 days rather than 12. Taking
 * the offset that covers the most days is never worse and is usually exact.
 *
 * Ties keep the most recent offset, since the loop starts at today.
 */
export function dominantOffsetMinutes(today: number, days: number): number {
  const counts = new Map<number, number>();

  for (let index = 0; index < days; index++) {
    const offset = toDate(today - index).getTimezoneOffset();

    counts.set(offset, (counts.get(offset) ?? 0) + 1);
  }

  let dominant = 0;
  let mostDays = -1;

  for (const [offset, count] of counts) {
    if (count > mostDays) {
      dominant = offset;
      mostDays = count;
    }
  }

  return dominant;
}

/**
 * The hour-of-day series shifted from UTC into the reader's own zone, zero-filled to 24 entries.
 *
 * **The shift belongs here and not on the server.** The response is cached per tenant, and a tenant
 * has no timezone — the browser is the only party that knows its offset. The daily buckets elsewhere
 * stay UTC because a shop's trading hours keep UTC and local days aligned; here the hour *is* the
 * information, so it has to move.
 *
 * **One offset for the whole window, and in a DST zone that is approximate by construction.** The
 * server aggregates every day in the window into 24 buckets before it reaches the wire, so which
 * sale happened on which side of a transition is information that no longer exists here — no
 * arithmetic on this side can recover it. {@link dominantOffsetMinutes} therefore picks the offset
 * covering the most days, which leaves at worst the minority stretch of a straddled window off by
 * an hour. Making it exact means the server sending hour buckets per day (24 × 90 rows instead of
 * 24) — a payload and contract change, weighed against an hour's error on part of the window twice
 * a year, and not taken.
 *
 * Offsets that are not whole hours (India, Nepal, parts of Australia) round to the nearest hour
 * rather than splitting a bucket across two. The alternative is redistributing a count nobody
 * measured at that resolution.
 */
export function localHours(hourly: readonly SalesHourDto[], offsetMinutes: number): Totals[] {
  const shift = Math.round(-offsetMinutes / 60);
  const hours: Totals[] = Array.from({ length: 24 }, () => ({ ...EMPTY }));

  for (const row of hourly) {
    addInto(hours[(((row.hour + shift) % 24) + 24) % 24], measuresOf(row));
  }

  return hours;
}
