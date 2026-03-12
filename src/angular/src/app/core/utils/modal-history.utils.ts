import { DestroyRef, effect, Injector, Signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { fromEvent } from 'rxjs';

interface CreateModalHistorySyncOptions {
  destroyRef: DestroyRef;
  injector: Injector;
  modalState: string;
  isVisible: Signal<boolean>;
  close: () => void;
}

export interface ModalHistorySync {
  pushEntry: () => void;
}

export function createModalHistorySync(options: CreateModalHistorySyncOptions): ModalHistorySync {
  if (globalThis.window === undefined) {
    return {
      pushEntry: () => {
        return;
      },
    };
  }

  let historyEntryPushed = false;
  let backInProgress = false;

  fromEvent<PopStateEvent>(globalThis, 'popstate')
    .pipe(takeUntilDestroyed(options.destroyRef))
    .subscribe(() => {
      if (backInProgress) {
        backInProgress = false;
        return;
      }
      if (historyEntryPushed && options.isVisible()) {
        historyEntryPushed = false;
        options.close();
      }
    });

  effect(
    () => {
      if (!options.isVisible() && historyEntryPushed) {
        historyEntryPushed = false;
        backInProgress = true;
        history.back();
      }
    },
    { injector: options.injector },
  );

  options.destroyRef.onDestroy(() => {
    historyEntryPushed = false;
    backInProgress = false;
  });

  return {
    pushEntry: () => {
      if (historyEntryPushed) {
        return;
      }
      const existingState =
        typeof history.state === 'object' && history.state !== null
          ? (history.state as Record<string, unknown>)
          : {};
      history.pushState({ ...existingState, modal: options.modalState }, '');
      historyEntryPushed = true;
    },
  };
}
