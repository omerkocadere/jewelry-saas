import type {
  InventoryDayDto,
  SalesDayDto,
  SalesHourDto,
  SalesPeriodStartsDto,
} from '@core/api/models';

/**
 * The three quantities the whole sales section switches between.
 *
 * Declared here, in the pure layer, rather than on the table that renders it: this file,
 * `pulse-metrics.ts` and `stock-shares.ts` all speak in this vocabulary, and all three were reaching
 * up into a *component* file for the type. That import runs the wrong way and is one re-export away
 * from a cycle — the first time `ranking-table.ts` needs anything from here, it closes.
 *
 * **A metric is named for the member of {@link Totals} it reads**, so reading one is `totals[metric]`
 * — no accessor, and no branching at any use.
 */
export type RankingMetric = 'count' | 'gold' | 'silver';

/**
 * What the period report reads: the analysis section's three, and what the pieces sold for.
 *
 * A wider type rather than a fourth {@link RankingMetric}: the twelve-month charts, the ranking table
 * and the records are cut by has and by piece, and none of them carries a revenue series. Money is
 * read where a period is short enough for it to mean one thing — across a year of gold prices, two
 * lira totals are in two different liras, which is the whole reason the analysis counts in has.
 */
export type PeriodMetric = RankingMetric | 'revenue';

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
  /** What the day's pieces sold for, in the report's currency. Nought on the intake series. */
  revenue: number;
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
  revenue: number;
}

/**
 * A zero reading. Only ever spread or used as a reduce seed — nothing here mutates it, and
 * {@link addInto} is deliberately not exported so nothing outside can.
 */
export const EMPTY: Totals = { count: 0, gold: 0, silver: 0, revenue: 0 };

/**
 * The measures, added. One definition rather than the seven hand-written copies this had grown:
 * revenue joining the three was this edit and the two beside it, not a search for every place that
 * spelled the sum out.
 */
export function addTotals(a: Totals, b: Totals): Totals {
  return {
    count: a.count + b.count,
    gold: a.gold + b.gold,
    silver: a.silver + b.silver,
    revenue: a.revenue + b.revenue,
  };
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
 * The measures, scaled by one factor — an average, or a share of a period.
 *
 * The other half of the algebra `addTotals` opens. Without it the scalar map was spelled out twice
 * with different operators (`/ traded.length` in one place, `* share` in the other), so a fourth
 * measure was three edits and a grep for one copy would not find the other.
 */
export function scaleTotals(totals: Totals, factor: number): Totals {
  return {
    count: totals.count * factor,
    gold: totals.gold * factor,
    silver: totals.silver * factor,
    revenue: totals.revenue * factor,
  };
}

/** The same sum in place, for the bucket loops that would otherwise reallocate once per point. */
function addInto(slot: Totals, point: Totals): void {
  slot.count += point.count;
  slot.gold += point.gold;
  slot.silver += point.silver;
  slot.revenue += point.revenue;
}

/**
 * How every sales aggregate arrives on the wire — the server's names for the same three measures.
 *
 * Shared by the daily, hourly and period-breakdown rows, so the one place that translates those names into
 * {@link Totals} is {@link measuresOf} and not each caller.
 *
 * **`fineValue*`, not `pure*`.** These are what the fişler sealed each sold piece at — its milyem *plus*
 * its işçilik. `InventoryDayDto` measures the same substance and still arrives under its own names
 * (`fineCost*`), because it is read off the cards rather than off a seal; {@link intakePoints} maps it by
 * hand for that reason alone.
 */
export interface SalesMeasures {
  saleCount: number;
  fineValueGoldGrams: number;
  fineValueSilverGrams: number;
  /**
   * What the pieces sold for. On the daily, monthly and period rows only — the hourly rhythm and the
   * all-time records are cut by has and by piece, and read as nought here.
   */
  revenue?: number;
}

/** A wire row as a reading this module can add up. */
export function measuresOf(row: SalesMeasures): Totals {
  return {
    count: row.saleCount,
    gold: row.fineValueGoldGrams,
    silver: row.fineValueSilverGrams,
    revenue: row.revenue ?? 0,
  };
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

/** The first day of the month containing `day`. */
export function startOfMonth(day: number): number {
  const date = toDate(day);

  return Math.round(Date.UTC(date.getUTCFullYear(), date.getUTCMonth(), 1) / DAY_MS);
}

/**
 * The same calendar day one year earlier — 11 Oct 2026 is 11 Oct 2025 — clamped to the month's length,
 * so 29 Feb lands on 28 Feb rather than spilling into March. By the calendar, not by 365 days: the
 * days a year-over-year comparison sets side by side are the ones on the same date.
 */
export function yearEarlier(day: number): number {
  const date = toDate(day);
  const year = date.getUTCFullYear() - 1;
  const month = date.getUTCMonth();
  const lastOfMonth = new Date(Date.UTC(year, month + 1, 0)).getUTCDate();

  return Math.round(Date.UTC(year, month, Math.min(date.getUTCDate(), lastOfMonth)) / DAY_MS);
}

export function salesPoints(days: readonly SalesDayDto[]): DailyPoint[] {
  return days.map((d) => ({ day: toDayNumber(d.date), ...measuresOf(d) }));
}

/**
 * What left the shelf, day by day: the barcoded pieces among {@link salesPoints}.
 *
 * **The only series stock can be set beside.** A day's sales are everything a fiş sold — and two
 * çeyrek out of the drawer are sales that were never stock. Drawn against the day's intake they
 * would read as the case emptying, on the chart whose whole job is to say whether it is.
 */
export function shelfPoints(days: readonly SalesDayDto[]): DailyPoint[] {
  return days.map((d) => ({
    day: toDayNumber(d.date),
    count: d.shelfSaleCount,
    gold: d.shelfFineValueGoldGrams,
    silver: d.shelfFineValueSilverGrams,
    // Asked of this series by nobody: it is read in pieces and in has, against stock.
    revenue: 0,
  }));
}

/**
 * The intake series, in the same has as {@link shelfPoints} — `net gram × (milyem + işçilik)` per piece.
 *
 * **That the two match is the whole point of the chart they feed**: it draws what came in against what
 * went out, and a nominal intake side made a tenant that took in exactly what it sold read as emptying out
 * by its own labour bill. Mapped by hand rather than through {@link measuresOf} only because the server
 * names these members after what they are read from — the cards, not a fiş's seal.
 */
export function intakePoints(days: readonly InventoryDayDto[]): DailyPoint[] {
  return days.map((d) => ({
    day: toDayNumber(d.date),
    count: d.productCount,
    gold: d.fineCostGoldGrams,
    silver: d.fineCostSilverGrams,
    // Stock taken in was not sold for anything.
    revenue: 0,
  }));
}

/**
 * The metal a reading is weighed in: whichever of the two weighs more, gold on a tie.
 *
 * For a figure that has to be in one metal though nobody chose which — a breakdown row's has
 * column, the rate tile of a reader counting pieces — so a silver-only jeweler is never shown a
 * column of zero grams of gold.
 */
export function heavierMetal(totals: Pick<Totals, 'gold' | 'silver'>): 'gold' | 'silver' {
  return totals.silver > totals.gold ? 'silver' : 'gold';
}

export function sumRange(points: readonly DailyPoint[], range: DayRange): Totals {
  return points.reduce<Totals>(
    (total, point) =>
      point.day < range.from || point.day > range.to ? total : addTotals(total, point),
    EMPTY,
  );
}

/**
 * The days a period figure covers so far — the period start through today, both ends inclusive.
 *
 * @param starts The three boundaries as the server cut them (`SalesReportDto.periodStarts`), so the
 * totals here and the period breakdown on the same response cannot disagree about where today began.
 */
export function pulseWindow(period: PulsePeriod, starts: SalesPeriodStartsDto): DayRange {
  const today = toDayNumber(starts.day);

  if (period === 'day') return { from: today, to: today };

  return { from: toDayNumber(period === 'week' ? starts.week : starts.month), to: today };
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

/** One bucket of a rolled-up series. */
export interface Bucket extends Totals {
  /** First day of the bucket, for labelling. */
  start: number;
}

/**
 * The last `weeks` ISO weeks, oldest first, zero-filled — including the current partial one.
 *
 * Zero-filled rather than sparse because a gap in a trend line is a lie: a week with no sales is a
 * point on the baseline, not a segment drawn straight over it as if the tenant had been closed. Days
 * older than the window are dropped rather than folded into the oldest bucket.
 */
export function weeklyBuckets(
  points: readonly DailyPoint[],
  today: number,
  weeks: number,
): Bucket[] {
  const oldest = startOfWeek(today) - (weeks - 1) * 7;
  const buckets = new Map<number, Bucket>(
    Array.from({ length: weeks }, (_, index) => oldest + index * 7).map((start) => [
      start,
      { start, ...EMPTY },
    ]),
  );

  for (const point of points) {
    const bucket = buckets.get(startOfWeek(point.day));

    if (bucket) addInto(bucket, point);
  }

  return [...buckets.values()];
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
 * stay UTC because a tenant's trading hours keep UTC and local days aligned; here the hour *is* the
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
