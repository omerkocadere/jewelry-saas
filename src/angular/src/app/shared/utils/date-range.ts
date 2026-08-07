import { format } from 'date-fns';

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

/** `{ after, before }` as `yyyy-MM-dd`, or undefined while the range is incomplete. */
export function formatRange(
  range: DateRange | undefined,
): { after: string; before: string } | undefined {
  return isCompleteRange(range)
    ? { after: format(range[0], 'yyyy-MM-dd'), before: format(range[1], 'yyyy-MM-dd') }
    : undefined;
}
