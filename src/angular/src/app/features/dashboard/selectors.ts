import type { TranslateFn } from '@core/i18n';

/**
 * The plumbing behind the dashboard's five selectbuttons — the parts every one of them needs and
 * none of them should spell out for itself.
 */

/**
 * A selectbutton's options: each value paired with `{keyPrefix}.{value}` translated.
 *
 * Every selector on this page keys its labels on its own values, so the mapping was written out
 * five times. Generic in `T` so the caller keeps its literal union — `metric` and `dimension` are
 * `linkedSignal`s typed off these arrays, and a widened `string` would take the type-checking with
 * it.
 *
 * `t` is passed rather than injected, per the pattern {@link TranslateFn} documents: called from a
 * `computed`, the caller's own `t` is what establishes the language dependency, so switching
 * language relabels the buttons without a reload.
 */
export function labelledOptions<T extends string>(
  t: TranslateFn,
  values: readonly T[],
  keyPrefix: string,
): { value: T; label: string }[] {
  return values.map((value) => ({ value, label: t(`${keyPrefix}.${value}`) }));
}
