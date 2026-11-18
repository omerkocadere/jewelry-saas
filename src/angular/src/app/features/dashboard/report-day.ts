/**
 * Which day the owner's panel is reading, and how that day travels between the address bar, the
 * report request and the calendar that picks it.
 *
 * **A day is a UTC calendar date written `YYYY-MM-DD`** — the same day the server cuts its reports
 * on. Pure and free of the clock except where it is handed one, like the rest of this folder's
 * arithmetic.
 */

const DAY_MS = 86_400_000;

/** `2026-10-03`, and only that: four digits, two, two. A zone or a time is not part of a day. */
const ISO_DAY = /^\d{4}-\d{2}-\d{2}$/;

/** Today as the server counts it: the UTC calendar date. */
export function utcToday(now: Date = new Date()): string {
  return now.toISOString().slice(0, 10);
}

/**
 * The day the panel should read its report as of — or `null` for "as it stands now".
 *
 * **Null for today as well as for nothing.** Today asked for by its date is still the day being
 * written, and the server reads it live either way; treating the two as one keeps a single cached
 * report for it and a single meaning for "live" on the page (the to-do strip, the running rule).
 *
 * **Null for anything that is not a real day that has ended.** The value arrives from the address
 * bar, where anything can be typed: a day that has not come has no report, and a string that is not
 * a date must not be sent to the server as one.
 */
export function reportDay(param: string | undefined | null, today: string): string | null {
  if (!param || !ISO_DAY.test(param)) return null;

  const instant = Date.parse(param);

  // `Date.parse` rolls "2026-02-30" over to March 2nd; a day that does not read back as itself is
  // not a day on the calendar.
  if (Number.isNaN(instant) || new Date(instant).toISOString().slice(0, 10) !== param) return null;

  // Two `YYYY-MM-DD` strings order as their dates do.
  return param < today ? param : null;
}

/**
 * A day as an instant to hand a date formatter: its own midnight in UTC.
 *
 * **Never hand the formatter the string.** Angular reads a date-only string as midnight in the
 * reader's own zone, and every day on this dashboard is printed in UTC — so anywhere ahead of UTC,
 * which is where every tenant using this is, the bare string prints as the evening before: a page
 * headed "3 Ekim" over the report for the 4th. Built from the string with its zone spelled out, the
 * day prints as itself everywhere.
 */
export function toUtcDate(day: string): Date {
  return new Date(`${day}T00:00:00Z`);
}

/** The day `days` after `day` — or before it, for a negative count. */
export function shiftDay(day: string, days: number): string {
  return new Date(Date.parse(day) + days * DAY_MS).toISOString().slice(0, 10);
}
