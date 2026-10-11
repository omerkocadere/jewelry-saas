import type { Signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { EMPTY, interval } from 'rxjs';
import { switchMap } from 'rxjs/operators';

/** What {@link reloadWhile} keeps fresh — any `resource()`, `rxResource()` or `httpResource()`. */
interface Reloadable {
  reload(): unknown;
}

/**
 * Calls `onTick` every `everyMs` while `active` is true, and not at all while it is false.
 *
 * <p><b>A subscription rather than an effect over a signal</b>, because a timer is an event and not
 * state: routed through a signal, it needed a running count to survive signal equality and an effect
 * that read a value only to discard it. `switchMap` tears the interval down the moment `active` goes
 * false, so nothing ticks for a screen with nothing on it to keep moving.</p>
 *
 * <p>Call from an injection context: the subscription ends with it.</p>
 */
export function tickWhile(active: Signal<boolean>, everyMs: number, onTick: () => void): void {
  toObservable(active)
    .pipe(
      switchMap((on) => (on ? interval(everyMs) : EMPTY)),
      takeUntilDestroyed(),
    )
    .subscribe(onTick);
}

/**
 * Reloads `resource` every `everyMs` while `active` is true, and not at all while it is false — a
 * list with nothing on it to keep fresh asks for nothing meanwhile. See {@link tickWhile}.
 *
 * <p><b>`reload`, not a new request.</b> A resource reloading keeps its previous value on screen while
 * the next one is fetched — status `reloading`, not `loading` — so figures being re-confirmed never
 * blink out. And `reload()` is a no-op while a load is already in flight, so a slow answer is never
 * stacked under the next tick.</p>
 */
export function reloadWhile(active: Signal<boolean>, resource: Reloadable, everyMs: number): void {
  tickWhile(active, everyMs, () => resource.reload());
}
