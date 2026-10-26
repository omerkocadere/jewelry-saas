import type {
  ReportCalendarDayDto,
  ReportCountDto,
  ReportDayDto,
  ReportFiguresDto,
  ReportHourDto,
  ReportPaymentDto,
} from '@core/api/models';

/**
 * The report's arithmetic between the server's figures and the charts — buckets, folds, grids and ratios. Pure, so
 * each is pinned by its spec; the figures themselves are defined once, on the server
 * (`OrderTrackingReportBuilder`).
 */

const DAY_MS = 86_400_000;

/** `"2026-10-26"` → whole days since the epoch; ISO date-only strings parse as UTC midnight. */
export function dayNumber(iso: string): number {
  return Math.round(Date.parse(iso) / DAY_MS);
}

/** The inverse, as an ISO day. */
export function isoDay(day: number): string {
  return new Date(day * DAY_MS).toISOString().slice(0, 10);
}

/** The Monday of a day's week. */
function mondayOf(day: number): number {
  return day - ((new Date(day * DAY_MS).getUTCDay() + 6) % 7);
}

/**
 * How long the open orders have waited, in seven buckets — the last one open-ended. Judgment, recorded in
 * `docs/DASHBOARD-THRESHOLDS.md`: a working week split finely, then the long tail.
 */
export const WAITING_BUCKETS: readonly (readonly [number, number | null])[] = [
  [0, 1],
  [2, 3],
  [4, 5],
  [6, 7],
  [8, 10],
  [11, 14],
  [15, null],
];

export interface WaitingBucket {
  from: number;
  to: number | null;
  value: number;
}

export function bucketWaiting(rows: readonly ReportCountDto[]): WaitingBucket[] {
  return WAITING_BUCKETS.map(([from, to]) => ({
    from,
    to,
    value: rows
      .filter((row) => row.days >= from && (to === null || row.days <= to))
      .reduce((sum, row) => sum + row.orders, 0),
  }));
}

/**
 * Days up to two months, weeks beyond: 62 bars still fit a phone's card as a trend, a quarter's 90 do not.
 * Judgment, recorded in `docs/DASHBOARD-THRESHOLDS.md`.
 */
const DAILY_MAX = 62;

export function trendGrain(days: readonly ReportDayDto[]): 'day' | 'week' {
  return days.length <= DAILY_MAX ? 'day' : 'week';
}

/** The day series summed into Monday weeks, each named by its Monday. */
export function foldWeeks(days: readonly ReportDayDto[]): ReportDayDto[] {
  const weeks = new Map<number, ReportDayDto>();

  for (const day of days) {
    const monday = mondayOf(dayNumber(day.day));
    const week = weeks.get(monday);
    weeks.set(
      monday,
      week
        ? {
            ...week,
            webOrders: week.webOrders + day.webOrders,
            whatsAppOrders: week.whatsAppOrders + day.whatsAppOrders,
            revenue: week.revenue + day.revenue,
            lastYearOrders: week.lastYearOrders + day.lastYearOrders,
            lastYearRevenue: week.lastYearRevenue + day.lastYearRevenue,
          }
        : { ...day, day: isoDay(monday) },
    );
  }

  return [...weeks.values()];
}

export type HourChannel = 'all' | 'Web' | 'WhatsApp';

/** Seven weekday rows (Monday first) of twenty-four hours, zero-filled, for one channel or both. */
export function hourGrid(hours: readonly ReportHourDto[], channel: HourChannel): number[][] {
  const grid = Array.from({ length: 7 }, () => Array.from({ length: 24 }, () => 0));

  for (const cell of hours) {
    if (channel !== 'all' && cell.channel !== channel) continue;
    grid[cell.isoWeekday - 1][cell.hour] += cell.orders;
  }

  return grid;
}

/** The order calendar's year: 364 days ending today. */
const CALENDAR_DAYS = 364;

export interface CalendarWeeks {
  /** The Monday of each column, oldest first. */
  weekStarts: string[];
  /** `rows[weekday][week]`, Monday first — orders that day, zero where there were none. */
  rows: number[][];
}

/** Whole Monday-to-Sunday weeks from the one holding the calendar's first day to the one holding today. */
export function calendarWeeks(
  days: readonly ReportCalendarDayDto[],
  today: string,
): CalendarWeeks {
  const end = dayNumber(today);
  const firstMonday = mondayOf(end - CALENDAR_DAYS + 1);
  const weekCount = (mondayOf(end) - firstMonday) / 7 + 1;
  const orders = new Map(days.map((d) => [dayNumber(d.day), d.orders]));

  return {
    weekStarts: Array.from({ length: weekCount }, (_, week) => isoDay(firstMonday + week * 7)),
    rows: Array.from({ length: 7 }, (_, weekday) =>
      Array.from(
        { length: weekCount },
        (_, week) => orders.get(firstMonday + week * 7 + weekday) ?? 0,
      ),
    ),
  };
}

/** A part of a whole, in percent; null where the whole is nothing — never NaN on a new shop's page. */
export function share(part: number, whole: number): number | null {
  return whole === 0 ? null : (part / whole) * 100;
}

/** Ciro per order that made it. */
export function averageBasket(figures: ReportFiguresDto): number | null {
  return figures.revenueOrders === 0 ? null : figures.revenue / figures.revenueOrders;
}

/**
 * The share of a payment method's new sales that came to nothing — cancelled or sent back — out of those whose outcome
 * is known (`settled`: delivered, returned or cancelled). A parcel still on its way can yet be refused at the door, so
 * counting it would pull a cash-on-delivery refusal rate down.
 */
export function lossRate(payment: ReportPaymentDto): number | null {
  return share(payment.cancelled + payment.returned, payment.settled);
}

/**
 * Whether a fall against the window before is held back as unproven — `toneOf`'s running rule. Only while today, still
 * going, is a large part of the window: a week. Over 30 days today is a thirtieth, and holding back every fall would
 * mean a 40% drop in orders never read red. Judgment, in `docs/DASHBOARD-THRESHOLDS.md`.
 */
export function comparesWhileRunning(days: number, endsToday: boolean): boolean {
  return endsToday && days <= RUNNING_MAX_DAYS;
}

const RUNNING_MAX_DAYS = 7;

/** The server's reach for a custom range, both days included — `ReportWindow.MaxDays`. */
const MAX_RANGE_DAYS = 400;

/** A picked range the server would refuse: asked of the picker before any request goes out. */
export function rangeTooLong(from: Date, to: Date): boolean {
  const days = Math.round(
    (Date.UTC(to.getFullYear(), to.getMonth(), to.getDate()) -
      Date.UTC(from.getFullYear(), from.getMonth(), from.getDate())) /
      DAY_MS,
  );
  return days >= MAX_RANGE_DAYS;
}

/**
 * Whether a comparison window lies wholly inside the stored history. One that starts before the first stored order
 * holds only its tail — the panel took in orders from 30 days before the shop connected — so a percentage against it
 * ("+1.547%") measures the import, not the shop.
 */
export function comparable(firstOrderDay: string | null, windowFrom: string): boolean {
  return firstOrderDay !== null && windowFrom >= firstOrderDay;
}

/** The change from a base, in percent; null against nothing — a first figure is not "+100%". */
export function change(current: number, base: number): number | null {
  return base === 0 ? null : ((current - base) / base) * 100;
}

export interface LabelledValue {
  label: string;
  value: number;
}

/** The first `count` rows as they are, and the rest summed into one under `otherLabel`. */
export function foldTop(
  rows: readonly LabelledValue[],
  count: number,
  otherLabel: string,
): LabelledValue[] {
  if (rows.length <= count) return [...rows];

  const rest = rows.slice(count).reduce((sum, row) => sum + row.value, 0);
  return [...rows.slice(0, count), { label: otherLabel, value: rest }];
}
