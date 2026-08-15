import { computed, Signal } from '@angular/core';
import type { TranslateFn } from '@core/i18n';
import { mediaQuerySignal } from '@core/utils/media-query.signal';

/**
 * The plumbing behind the dashboard's five selectbuttons — the parts every one of them needs and
 * none of them should spell out for itself.
 */

/**
 * The PrimeNG `size` the dashboard's viewport-wide selectors take.
 *
 * Tailwind's `lg` (1024px), not `NavigationStore.isMobile`'s 768px — these want a different
 * threshold than the sidebar's drawer/rail switch: `small` up to and including tablet, where a
 * control shares the viewport with the drawer's tap targets, and PrimeNG's normal size only once
 * there is a full desktop rail's worth of room either side.
 *
 * A function rather than a shared signal because `mediaQuerySignal` ties its listener to the calling
 * injector's lifetime; each component gets its own and drops it on destroy. Must therefore be called
 * from an injection context (a field initializer or constructor).
 */
export function selectorSizeSignal(): Signal<'small' | undefined> {
  const isLargeScreen = mediaQuerySignal('(min-width: 1024px)');

  return computed(() => (isLargeScreen() ? undefined : 'small'));
}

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
