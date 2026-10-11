import type { TranslateFn } from '@core/i18n';

/**
 * A picker's options: each value paired with `{keyPrefix}.{value}` translated.
 *
 * <p>Every select and selectbutton that offers an enum keys its labels on its own values, so this
 * mapping was written out wherever one was drawn — five times on the dashboard alone, where it
 * first lived, and then again on each list that grew a status or a kind filter. Each copy put a
 * key prefix in one more file, with nothing to catch a missed rename.</p>
 *
 * <p>Generic in `T` so the caller keeps its literal union: a signal typed off these values would
 * lose its type-checking to a widened `string`.</p>
 *
 * <p>`t` is passed rather than injected, per the pattern {@link TranslateFn} documents: called from
 * a `computed`, the caller's own `t` is what establishes the language dependency, so switching
 * language relabels the options without a reload.</p>
 */
export function labelledOptions<T extends string>(
  t: TranslateFn,
  values: readonly T[],
  keyPrefix: string,
): { value: T; label: string }[] {
  return values.map((value) => ({ value, label: t(`${keyPrefix}.${value}`) }));
}
