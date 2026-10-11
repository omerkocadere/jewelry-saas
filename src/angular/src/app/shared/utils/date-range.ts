import { format, parseISO } from 'date-fns';

/**
 * A `p-datepicker[selectionMode="range"]` value. Between the two clicks the widget emits
 * `[start, null]`, so "has a value" and "has a range" are not the same question.
 */
export type DateRange = Date[] | null;

/** True once both ends are picked. */
export function isCompleteRange(range: DateRange | undefined): range is [Date, Date] {
  return Array.isArray(range) && range.length === 2 && range[1] != null;
}

/**
 * The value a filter should be judged by: a half-picked range is not a filter yet, so it reads as
 * unset. Lets the datepicker bind straight to the form model — the widget shows the first click
 * immediately while the query, the "active filters" badge and the page reset all stay put until the
 * second one lands.
 */
export function completeRangeOnly(range: DateRange | undefined): DateRange {
  return isCompleteRange(range) ? range : null;
}

/**
 * A picked day as `yyyy-MM-dd` — the day the jeweler pointed at, read off the clock they picked it
 * on.
 *
 * <p>Never `toISOString()`. A `Date` is an instant, and the instant behind local midnight is 21:00
 * the day before at UTC+3; any backend that then takes its *date* lands a day early. Sending the
 * calendar day itself leaves nothing to slip.</p>
 */
export function formatDay(date: Date | null | undefined): string | undefined {
  return date ? format(date, 'yyyy-MM-dd') : undefined;
}

/**
 * A `yyyy-MM-dd` day as a `Date`: midnight on that calendar date in the reader's own zone — the
 * inverse of {@link formatDay}, and what a calendar control wants to be handed.
 *
 * <p>Never `new Date(day)`. A date-only string is read as midnight UTC, which west of Greenwich is
 * still the day before: the 3rd handed to a picker in Lisbon shows the 2nd. What crosses between a
 * day and a `Date` is the date on the face of the calendar and nothing else.</p>
 */
export function parseDay(day: string): Date {
  return parseISO(day);
}

/** `{ after, before }` as `yyyy-MM-dd`, or undefined while the range is incomplete. */
export function formatRange(
  range: DateRange | undefined,
): { after: string; before: string } | undefined {
  return isCompleteRange(range)
    ? { after: format(range[0], 'yyyy-MM-dd'), before: format(range[1], 'yyyy-MM-dd') }
    : undefined;
}
