import { DOCUMENT, effect, inject, Signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { fromEvent } from 'rxjs';

interface ModalHistorySyncOptions {
  /** Tag written into `history.state.modal`, so an entry can be told apart in the stack. */
  modalState: string;
  isVisible: Signal<boolean>;
  close: () => void;
}

export interface ModalHistorySync {
  pushEntry: () => void;
}

/**
 * Wires a modal to the browser's back button: opening pushes a history entry, Back closes the modal
 * instead of leaving the page, and closing by any other means pops the entry back off.
 *
 * Must be called from an injection context, which also scopes the teardown. A no-op outside a
 * browser.
 */
export function injectModalHistorySync({
  modalState,
  isVisible,
  close,
}: ModalHistorySyncOptions): ModalHistorySync {
  const window = inject(DOCUMENT).defaultView;

  if (!window) {
    return { pushEntry: () => undefined };
  }

  const { history } = window;

  /** Whether *our* entry is currently on the stack — what keeps pushEntry idempotent. */
  let entryPushed = false;
  /** Set while our own `history.back()` is in flight, so its popstate isn't read as a user Back. */
  let selfInflictedBack = false;

  fromEvent<PopStateEvent>(window, 'popstate')
    .pipe(takeUntilDestroyed())
    .subscribe(() => {
      if (selfInflictedBack) {
        selfInflictedBack = false;
        return;
      }
      if (entryPushed && isVisible()) {
        entryPushed = false;
        close();
      }
    });

  // Closed by any other means (Escape, the X, a backdrop click) — pop our entry back off so the
  // stack matches what is on screen.
  effect(() => {
    if (!isVisible() && entryPushed) {
      entryPushed = false;
      selfInflictedBack = true;
      history.back();
    }
  });

  return {
    pushEntry: () => {
      if (entryPushed) {
        return;
      }
      const existingState =
        typeof history.state === 'object' && history.state !== null
          ? (history.state as Record<string, unknown>)
          : {};
      history.pushState({ ...existingState, modal: modalState }, '');
      entryPushed = true;
    },
  };
}
