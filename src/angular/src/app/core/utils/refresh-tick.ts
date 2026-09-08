import { DOCUMENT, inject, type Signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { EMPTY, fromEvent, interval } from 'rxjs';
import { map, scan, startWith, switchMap } from 'rxjs/operators';

/**
 * A counter that steps every `periodMs` while the tab is in front, and stops entirely while it is
 * behind.
 *
 * <p>For a read whose answer goes stale on its own while nobody touches the screen — a rate feed
 * that falls out of its freshness window, say. Read it inside an `rxResource`'s `params`, or read it
 * in an effect that calls `reload()`; `reload()` is the right one wherever the previous answer must
 * stay on screen while the new one is in flight, since a changed `params` object drops the resolved
 * stream and blanks the view.</p>
 *
 * <p><b>Gated on visibility, and torn down rather than left running</b> — the shape `valuable-quote`
 * uses for a dialog that is closed. A POS tab somebody left open overnight would otherwise poll until
 * morning. Coming back to a tab that sat hidden asks again at once (`startWith` inside the
 * `switchMap`), which is precisely when the answer is most likely to have changed.</p>
 *
 * <p>The `scan` sits <i>outside</i> the `switchMap` so a restart continues the count rather than
 * emitting `0` again: signals compare with `Object.is`, and a repeated number is not a change, so
 * that refresh would be dropped silently.</p>
 *
 * <p>Call from an injection context; `toSignal` unsubscribes on destroy. The number itself means
 * nothing — only that it changed.</p>
 */
export function injectVisibleTick(periodMs: number): Signal<number> {
  const document = inject(DOCUMENT);

  return toSignal(
    fromEvent(document, 'visibilitychange').pipe(
      startWith(null),
      map(() => document.visibilityState === 'visible'),
      switchMap((visible) => (visible ? interval(periodMs).pipe(startWith(0)) : EMPTY)),
      scan((n) => n + 1, 0),
    ),
    { initialValue: 0 },
  );
}
