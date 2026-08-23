import { DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  catchError,
  debounceTime,
  EMPTY,
  groupBy,
  mergeMap,
  Observable,
  Subject,
  switchMap,
  tap,
} from 'rxjs';

const DEBOUNCE_MS = 400;

/** What {@link injectOptimisticFavorites} hands back — read the effective state, flip it. */
export interface OptimisticFavorites {
  /** Effective star state for one row: the optimistic override wins over the last-fetched server value. */
  isFavorite(id: number, serverValue: boolean): boolean;
  /** Flip the star instantly and schedule the (debounced, per-row) write. */
  toggle(id: number, serverValue: boolean): void;
}

/**
 * Optimistic star state for an infinite-scroll grid, plus the debounced write behind it.
 *
 * Why an override map rather than patching the row: {@link TableState} owns an immutable accumulated
 * list with no per-item patch API, and mutating a DTO in place would not trigger change detection
 * under zoneless. So the star reads `override ?? serverValue` — the toggle flips the override
 * instantly (no reload, no scroll jump) and the next fetch brings the two back into agreement.
 *
 * Writes are grouped **per row** so a burst of clicks on ONE star debounces independently of every
 * other tile; a plain `debounceTime` on a shared stream would let tile B's click reset tile A's timer
 * and swallow it. `switchMap` inside each group cancels a still-in-flight request when a newer state
 * for the same row lands before it resolves. A failed write reverts the override — the global
 * interceptor has already shown the toast.
 *
 * `groupBy` is deliberately left **unbounded** (no `duration`). Closing idle groups would cap the live
 * inner pipelines, but a later click on a closed row opens a NEW group whose write can then overlap the
 * old group's still-in-flight one — two writes for one row, free to land out of order and leave the
 * server disagreeing with the star on screen. One group per row is what rules that out. The cost is one
 * small subscription per row ever toggled, and `takeUntilDestroyed` frees them all with the component,
 * so it is bounded by a single page visit rather than growing for the session.
 *
 * Must be called in an injection context; the subscription is torn down with the caller.
 *
 * @param write     issues the write for one row — e.g. `(id, next) => client.setAssetFavorite(id, { isFavorite: next })`.
 * @param onWritten optional success side-effect, for a grid whose own filters react to the new state.
 */
export function injectOptimisticFavorites(
  write: (id: number, next: boolean) => Observable<unknown>,
  onWritten?: (id: number, next: boolean) => void,
): OptimisticFavorites {
  const destroyRef = inject(DestroyRef);
  const overrides = signal(new Map<number, boolean>());
  const intents$ = new Subject<{ id: number; next: boolean }>();

  const setOverride = (id: number, value: boolean) =>
    overrides.update((m) => new Map(m).set(id, value));

  intents$
    .pipe(
      groupBy((intent) => intent.id),
      mergeMap((group$) =>
        group$.pipe(
          debounceTime(DEBOUNCE_MS),
          switchMap(({ id, next }) =>
            write(id, next).pipe(
              tap(() => onWritten?.(id, next)),
              catchError(() => {
                setOverride(id, !next);
                return EMPTY;
              }),
            ),
          ),
        ),
      ),
      takeUntilDestroyed(destroyRef),
    )
    .subscribe();

  const isFavorite = (id: number, serverValue: boolean) => overrides().get(id) ?? serverValue;

  return {
    isFavorite,
    toggle(id, serverValue) {
      const next = !isFavorite(id, serverValue);
      setOverride(id, next);
      intents$.next({ id, next });
    },
  };
}
