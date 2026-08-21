import { Signal, signal } from '@angular/core';

/**
 * Tracks which one id has an async action in flight — the "row spinner + disable while it runs" idiom
 * repeated, by hand, across every SuperAdmin list/grid row action (promote, publish/hide, upload).
 *
 * Guards re-entry itself: a second `run` while any id is already busy is a no-op, matching how these
 * screens disable every other row's controls for the duration of one write. Callers that need the
 * pre-write state applied optimistically (e.g. flipping a toggle before the request resolves, then
 * reverting in a `catch`) still can — `run` only owns the busy signal, not what `work` does inside it.
 */
export interface BusyTracker<TId> {
  readonly busyId: Signal<TId | null>;
  run(id: TId, work: () => Promise<void>): Promise<void>;
}

export function createBusyTracker<TId>(): BusyTracker<TId> {
  const busyId = signal<TId | null>(null);

  return {
    busyId,
    async run(id, work) {
      if (busyId() !== null) return;
      busyId.set(id);
      try {
        await work();
      } finally {
        busyId.set(null);
      }
    },
  };
}
