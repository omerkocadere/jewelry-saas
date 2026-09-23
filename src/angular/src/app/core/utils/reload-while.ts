import type { Signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { EMPTY, interval } from 'rxjs';
import { startWith, switchMap } from 'rxjs/operators';

/** What {@link reloadWhile} keeps fresh — any `resource()`, `rxResource()` or `httpResource()`. */
interface Reloadable {
  reload(): unknown;
}

export interface ReloadWhileOptions {
  /**
   * Asked each time `active` turns true: whether to reload at once rather than wait out the first
   * interval. Read then and only then — say "only if the answer on hand is old", and a tray reopened a
   * second after it closed does not re-ask for what it has just been told.
   */
  readonly immediate?: () => boolean;
}

/**
 * Reloads `resource` every `everyMs` while `active` is true, and not at all while it is false.
 *
 * <p><b>`reload`, not a new request.</b> A resource reloading keeps its previous value on screen while
 * the next one is fetched — status `reloading`, not `loading` — so figures being re-confirmed never
 * blink out. And `reload()` is a no-op while a load is already in flight, so a slow answer is never
 * stacked under the next tick.</p>
 *
 * <p><b>A subscription rather than an effect over a signal</b>, because a timer is an event and not
 * state: routed through a signal, it needed a running count to survive signal equality and an effect
 * that read a value only to discard it. `switchMap` tears the interval down the moment `active` goes
 * false, so a surface that stays mounted while closed — a dialog, a tray — asks for nothing
 * meanwhile.</p>
 *
 * <p>Call from an injection context: the subscription ends with it.</p>
 */
export function reloadWhile(
  active: Signal<boolean>,
  resource: Reloadable,
  everyMs: number,
  { immediate }: ReloadWhileOptions = {},
): void {
  toObservable(active)
    .pipe(
      switchMap((on) => {
        if (!on) return EMPTY;

        const ticks = interval(everyMs);

        return immediate?.() ? ticks.pipe(startWith(-1)) : ticks;
      }),
      takeUntilDestroyed(),
    )
    .subscribe(() => resource.reload());
}
