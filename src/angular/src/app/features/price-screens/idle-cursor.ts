import { DestroyRef, inject, signal, type Signal } from '@angular/core';

/** The pointer disappears after this long still, so a mouse left on a board does not sit on a price. */
const CURSOR_IDLE_MS = 3_000;

export interface IdleCursor {
  /** True once the pointer has been still for a while — bind it to `cursor-none`. */
  readonly idle: Signal<boolean>;
  /** Call on every pointer move: shows the pointer, and starts the wait over. */
  wake(): void;
}

/** A board's pointer, hidden while nobody moves it. Called in an injection context; ends with its owner. */
export function idleCursor(): IdleCursor {
  const idle = signal(true);
  let timer: ReturnType<typeof setTimeout> | undefined;

  inject(DestroyRef).onDestroy(() => clearTimeout(timer));

  return {
    idle: idle.asReadonly(),
    wake: () => {
      idle.set(false);
      clearTimeout(timer);
      timer = setTimeout(() => idle.set(true), CURSOR_IDLE_MS);
    },
  };
}
