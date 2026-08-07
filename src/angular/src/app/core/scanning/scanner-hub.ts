import { DOCUMENT } from '@angular/common';
import { DestroyRef, inject, Service, type Signal } from '@angular/core';
import { extractScanCode, MIN_KEYBOARD_CODE_LENGTH } from './scan-code';

/**
 * How long a half-typed buffer survives without a new keystroke.
 *
 * A reader delivers a whole code in one burst, so any real gap means the burst was abandoned —
 * someone bumped a key, or a scan was interrupted. Without this, that stray character would prefix
 * the next scan and turn a valid code into a lookup miss.
 */
const BUFFER_IDLE_MS = 1000;

/**
 * Buffer cap, generous on purpose: a QR code carries a full product URL and only becomes a short
 * code after {@link extractScanCode} strips it. Capping at the 50-character column width would
 * truncate the URL before it could be parsed.
 */
const MAX_BUFFER_LENGTH = 200;

/** What {@link ScannerHub} needs from a scan surface to route keystrokes to it. */
export interface KeyboardScanTarget {
  /** While this reads false the surface is invisible to the hub. */
  readonly enabled: Signal<boolean>;
  /** Swallow the keystrokes this surface consumes, so no browser shortcut fires behind it. */
  readonly intercept: boolean;
  accept(code: string): void;
}

/**
 * The one place in the app that listens for a HID barcode reader.
 *
 * A reader types. That leaves two problems no single screen can solve on its own, which is why this
 * is a singleton rather than a per-component listener:
 *
 * 1. **Who owns the keystrokes.** Screens nest — a transfer dialog opens over the product list,
 *    both want to scan. Targets register in order and the **last enabled one wins**, so opening a
 *    dialog takes the reader and closing it hands it straight back. Nothing has to know about
 *    anything else; the old code coordinated this with a reference-counted `pause()`/`resume()`
 *    plus one `if (dialogOpen) return` per screen, and the comments describing it had already
 *    drifted out of date.
 *
 *    Registration order is construction order, and a component is constructed before its own
 *    template's children — so a nested surface always registers after the one it opens over.
 * 2. **What counts as a scan.** See {@link MIN_KEYBOARD_CODE_LENGTH}.
 *
 * Keystrokes aimed at a text field are never a scan and are left alone, whatever `intercept` says —
 * that is what lets a scan surface hold a search box or a notes field.
 */
@Service()
export class ScannerHub {
  readonly #document = inject(DOCUMENT);
  /** Registration order; `#active` reads it back to front. */
  readonly #targets: KeyboardScanTarget[] = [];
  #buffer = '';
  #lastKeyAt = 0;
  /** Whoever the last keystroke went to, so a change of hands can drop a half-typed burst. */
  #lastTarget?: KeyboardScanTarget;

  constructor() {
    // Capture phase, so a scan is seen before any focused widget can consume it. That is outside
    // any one element, which is exactly why it cannot be a component `host` listener.
    this.#document.addEventListener('keydown', this.#onKeydown, true);
    inject(DestroyRef).onDestroy(() =>
      this.#document.removeEventListener('keydown', this.#onKeydown, true),
    );
  }

  /** Registers a scan surface. Call the returned function to give the reader back. */
  register(target: KeyboardScanTarget): () => void {
    this.#targets.push(target);
    return () => {
      const index = this.#targets.indexOf(target);
      if (index !== -1) this.#targets.splice(index, 1);
      if (this.#lastTarget === target) this.#lastTarget = undefined;
    };
  }

  get #active(): KeyboardScanTarget | undefined {
    for (let i = this.#targets.length - 1; i >= 0; i--) {
      if (this.#targets[i].enabled()) return this.#targets[i];
    }
    return undefined;
  }

  readonly #onKeydown = (event: KeyboardEvent): void => {
    const target = this.#active;
    if (!target || isEditable(event.target)) {
      this.#buffer = '';
      return;
    }

    // A burst half-typed on the surface underneath is not this one's to finish, and the idle timer
    // can miss it: a dialog opens and is scanned into well inside BUFFER_IDLE_MS.
    if (target !== this.#lastTarget) {
      this.#buffer = '';
      this.#lastTarget = target;
    }

    const now = Date.now();
    if (now - this.#lastKeyAt > BUFFER_IDLE_MS) this.#buffer = '';
    this.#lastKeyAt = now;

    // Only what a reader emits: printable characters, and the Enter that ends a burst. Swallowing
    // Tab and the arrows too would leave the surface keyboard-dead — `intercept` stops a stray
    // character reaching the browser, it does not take the keyboard away.
    const isCharacter = event.key.length === 1;
    if (target.intercept && (isCharacter || event.key === 'Enter')) {
      event.preventDefault();
      event.stopPropagation();
    }

    if (event.key === 'Enter') {
      const code = extractScanCode(this.#buffer);
      this.#buffer = '';
      if (code && code.length >= MIN_KEYBOARD_CODE_LENGTH) target.accept(code);
      return;
    }

    if (!isCharacter) return;
    if (this.#buffer.length < MAX_BUFFER_LENGTH) this.#buffer += event.key;
  };
}

/** Hoisted: `isEditable` runs on every keystroke in the app once any scan surface has been opened. */
const EDITABLE_TAGS = new Set(['INPUT', 'TEXTAREA', 'SELECT']);

/** Whether the keystroke is going somewhere the user is typing, rather than at the page. */
function isEditable(target: EventTarget | null): boolean {
  if (!(target instanceof HTMLElement)) return false;
  return EDITABLE_TAGS.has(target.tagName) || target.isContentEditable;
}
