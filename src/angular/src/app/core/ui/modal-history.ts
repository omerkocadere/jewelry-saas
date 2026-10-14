import { PlatformLocation } from '@angular/common';
import { Router } from '@angular/router';
import {
  DestroyRef,
  effect,
  inject,
  Service,
  type Signal,
  type WritableSignal,
} from '@angular/core';

/**
 * One open modal, as the stack sees it. Membership of `#open` *is* "owns a history entry" — or, while it
 * waits in `#deferred`, is about to.
 */
interface ModalEntry {
  /** Dismisses the modal. Returns false to decline — Back is then re-armed, not swallowed. */
  readonly close: () => boolean;
  /** The URL its entry was pushed at — see the navigation guard in {@link ModalHistory.pop}. */
  url: string;
}

/**
 * Makes the browser's Back button close the modal on top, instead of leaving the page.
 *
 * A phone has no Escape key and no close button under the thumb — Back *is* the close gesture, and
 * a modal that ignores it throws away everything the user was doing on the screen behind it.
 *
 * Opening pushes one history entry at the same URL; Back pops it and closes that modal. Closing by
 * any other route — Escape, the X, the backdrop, a successful save — pops the entry back off, so
 * the stack always matches what is on screen and Back never has to be pressed twice.
 *
 * **One entry per modal, closed innermost first.** Modals nest: the product list opens a detail
 * drawer, which opens an edit dialog. Each registers as it opens, so the stack mirrors the screen
 * and one Back closes one layer.
 *
 * Everything goes through {@link PlatformLocation} rather than `window.history` — same API, but it
 * is the abstraction the Router itself uses, so it stays correct off the browser.
 */
@Service()
export class ModalHistory {
  readonly #location = inject(PlatformLocation);
  readonly #router = inject(Router);

  /** Open modals, innermost last. */
  readonly #open: ModalEntry[] = [];

  /**
   * How many `back()` calls we made ourselves and have yet to see the `popstate` for.
   *
   * A counter rather than a flag: closing two nested modals in one turn fires two `back()` calls
   * before either `popstate` arrives, and a flag would let the second event through as if the user
   * had pressed Back.
   */
  #ownPops = 0;

  /**
   * Modals that opened while one of our own `back()` calls was still on its way, and so have not pushed yet.
   *
   * A `back()` picks its target when it is issued and lands later. An entry pushed in between sits in front of it
   * and is walked past: the traversal lands on the page's own entry, the modal believes it owns an entry that is
   * no longer behind it, and its Close then goes one back too far — off the page. It happens whenever one modal
   * closes and another opens in the same turn (the linked-transaction question handing over to the identity
   * dialog). Their pushes wait for the pop to land.
   */
  #deferred: ModalEntry[] = [];

  constructor() {
    const stopListening = this.#location.onPopState(() => this.#onPopState());
    inject(DestroyRef).onDestroy(stopListening);
  }

  /** Called when a modal becomes visible. */
  push(entry: ModalEntry): void {
    if (this.#open.includes(entry)) return;
    entry.url = this.#url;
    this.#open.push(entry);

    if (this.#ownPops > 0) {
      this.#deferred.push(entry);
      return;
    }
    this.#pushEntry(entry);
  }

  #pushEntry(entry: ModalEntry): void {
    // Same URL, new entry: the modal is a state of this page, not a place of its own. A URL would
    // have to survive a refresh, and a modal reopened from a cold load has no state to show.
    this.#location.pushState(
      { ...(this.#location.getState() as object | null), modalDepth: this.#open.length },
      '',
      entry.url,
    );
  }

  /**
   * Called when a modal is dismissed by anything other than Back — including its component being
   * destroyed while still open, which the navigation guard below already covers.
   */
  pop(entry: ModalEntry): void {
    const index = this.#open.lastIndexOf(entry);
    if (index === -1) return;
    const wasOnTop = index === this.#open.length - 1;
    this.#open.splice(index, 1);

    // It never got its entry, so there is nothing to take back.
    const waiting = this.#deferred.indexOf(entry);
    if (waiting !== -1) {
      this.#deferred.splice(waiting, 1);
      return;
    }

    // Only the top entry can be popped — `back()` walks the stack, it cannot reach into the middle
    // of it. A modal closing out of order (rare: they close innermost first) leaves its entry
    // behind, costing one extra Back press rather than closing the wrong thing.
    if (!wasOnTop) return;

    // A navigation closed this modal, rather than the user dismissing it — the mobile nav drawer
    // shuts the moment a menu entry is tapped. Going back here would cancel the very navigation
    // that closed it: traced in the browser as `back()` landing *after* the router's `pushState`,
    // which left the URL on the old page with `AbortError: Transition was skipped` in the console.
    //
    // Both halves are needed. `currentNavigation()` catches the drawer case, where the modal closes
    // after the navigation starts but before the URL is committed; the URL comparison catches a
    // modal that closes once the navigation has already finished.
    if (this.#router.currentNavigation() !== null || this.#url !== entry.url) return;

    this.#ownPops++;
    this.#location.back();
  }

  get #url(): string {
    return this.#location.pathname + this.#location.search + this.#location.hash;
  }

  #onPopState(): void {
    if (this.#ownPops > 0) {
      this.#ownPops--;
      if (this.#ownPops === 0) this.#flushDeferred();
      return;
    }
    const top = this.#open.pop();
    if (!top) return;

    // Declined — an operation is in flight. Put the entry back so Back stays armed rather than
    // being spent on nothing, and the press after the operation finishes closes the modal as
    // usual. Safe only because every request times out: a refusal that could last forever would
    // make the page inescapable, which is exactly what it did when the refusal was permanent.
    if (!top.close()) this.push(top);
  }

  /** Our own Back has landed: the modals that opened meanwhile take their entries now, in the order they opened. */
  #flushDeferred(): void {
    const waiting = this.#deferred.splice(0);
    for (const entry of waiting) {
      if (this.#open.includes(entry)) this.#pushEntry(entry);
    }
  }
}

/**
 * Ties a modal's open state to the Back button. Call it once, in an injection context.
 *
 * It hands the signal straight back, so a plain signal can be wrapped where it is declared:
 *
 * ```ts
 * readonly detailVisible = injectModalHistory(signal(false));
 * ```
 *
 * A `model()` cannot be wrapped — the compiler reads that call statically and rejects anything
 * around it (NG8110). Call it from the constructor instead and drop the return, which by then has
 * nothing left to say; a field holding it reads as state the component does not have:
 *
 * ```ts
 * readonly visible = model.required<boolean>();
 * constructor() {
 *   injectModalHistory(this.visible);
 * }
 * ```
 *
 * @param isOpen  the modal's visibility. A `model()` or a `signal()` is enough on its own.
 * @param close   how to dismiss it, when `isOpen` is derived or the modal may decline. Return
 *                `false` to decline — Back is re-armed rather than spent.
 */
export function injectModalHistory<T extends WritableSignal<boolean>>(visible: T): T;
export function injectModalHistory<T extends Signal<boolean>>(isOpen: T, close: () => boolean): T;
export function injectModalHistory<T extends Signal<boolean>>(isOpen: T, close?: () => boolean): T {
  const history = inject(ModalHistory);
  const entry: ModalEntry = {
    // Without an explicit `close`, the overloads guarantee `isOpen` is writable.
    close:
      close ??
      (() => {
        (isOpen as unknown as WritableSignal<boolean>).set(false);
        return true;
      }),
    url: '',
  };

  // The one thing `effect` is for: `isOpen` is the reactive source, and the browser's history is a
  // non-reactive API being driven from it. Nothing here writes a signal — Back does that, from the
  // `popstate` handler.
  effect(() => (isOpen() ? history.push(entry) : history.pop(entry)));

  inject(DestroyRef).onDestroy(() => history.pop(entry));

  return isOpen;
}
