import {
  computed,
  DestroyRef,
  effect,
  inject,
  signal,
  untracked,
  type Signal,
} from '@angular/core';
import { PRODUCT_CODE_MIN_LENGTH } from '@core/constants';
import { Subscription } from 'rxjs';
import { CameraDetector } from './camera-detector';
import { extractScanCode } from './scan-code';
import { ScannerHub, type KeyboardScanTarget } from './scanner-hub';

/**
 * How long the same code is ignored after it is accepted.
 *
 * Aimed at the device, not the user: a label held in front of the camera decodes several times a
 * second, and a reader can double-fire on one trigger pull. {@link Scanner.submit} is exempt —
 * someone typing a code twice means it twice.
 */
const REPEAT_COOLDOWN_MS = 2000;

/** Always-on default for {@link ScannerOptions.enabled}. */
const ALWAYS = signal(true).asReadonly();

/**
 * Where a code came from, which is not cosmetic: a value off a QR label and a value someone read
 * off a printed tag are looked up differently. `ScanProductQuery` takes `Auto` for the first — it
 * Sqids-decodes a ShortCode and, when it does, looks the product up **across tenants** — and
 * `ProductCode` for the second, which skips that detection and stays inside the tenant.
 */
export type ScanSource = 'reader' | 'typed';

export interface ScannerOptions {
  /**
   * Runs once per accepted code. Return the work so scans **queue**: the next code waits for this
   * to settle instead of being dropped. Losing a scan silently is the worst outcome available here
   * — the operator swept the tray and the item simply is not in the list.
   */
  handle: (code: string, source: ScanSource) => void | Promise<unknown>;
  /** While this reads false the surface is invisible to the reader. Defaults to always on. */
  enabled?: Signal<boolean>;
  /**
   * Swallow the keystrokes this surface consumes. For full-screen scan surfaces with no text
   * fields, where a stray character would otherwise scroll the page or open a browser find bar.
   */
  intercept?: boolean;
}

/** Camera half of a {@link Scanner}. Inert until {@link ScannerCamera.toggle} is called. */
export interface ScannerCamera {
  /** The user's intent. Stays true across {@link suspend}, so {@link resume} can bring it back. */
  readonly active: Signal<boolean>;
  /** The live MediaStream, for `<video [srcObject]>`. */
  readonly stream: Signal<MediaStream | null>;
  /** i18n key for a camera or detector failure. */
  readonly error: Signal<string | null>;
  toggle(): Promise<void>;
  /** Bind to the `<video>`'s `(loadedmetadata)` and `(canplay)`. Safe to call twice. */
  attach(video: HTMLVideoElement): void;
  /** Releases the hardware but keeps {@link active}, for a surface that covers the viewfinder. */
  suspend(): void;
  resume(): Promise<void>;
  stop(): void;
}

export interface Scanner {
  /** True while queued codes are still being handled. */
  readonly busy: Signal<boolean>;
  readonly camera: ScannerCamera;
  /**
   * Feeds a code the user typed. Same queue as a scan, and the handler is told it was `'typed'`.
   *
   * Returns `false` when what arrived is not a code — blank, or under
   * {@link PRODUCT_CODE_MIN_LENGTH}. Typed entry always means a *product code*: a ShortCode or a
   * barcode is read off a label, never typed. The floor lives here rather than in each dialog
   * because the two manual-entry surfaces had already drifted apart — one refused a one-character
   * code, the other fired a real lookup for it.
   *
   * No repeat cooldown, unlike a reader: an explicit Enter is neither a guess nor a device repeat.
   */
  submit(raw: string): boolean;
}

/**
 * Wires this component to the shared reader: HID keystrokes, camera, or both.
 *
 * ```ts
 * protected readonly scanner = injectScanner({
 *   enabled: computed(() => this.visible()),
 *   handle: (code) => this.addProduct(code),
 * });
 * ```
 *
 * Everything a scan surface used to hand-roll lives behind this: buffering keystrokes, telling a
 * scan from a keypress, handing the reader to whatever opened on top, suppressing device repeats,
 * queueing so nothing is lost, and the camera's start/attach/stop dance. Call it in an injection
 * context; the reader is released and the camera stopped on destroy.
 */
export function injectScanner(options: ScannerOptions): Scanner {
  const scanner = new ScannerHandle(options, inject(ScannerHub), inject(CameraDetector));

  // The camera is hardware, and nothing else tells it the surface went away: `destroy()` cannot
  // carry this, because `transfer-list.html` declares its dialog un-gated, so that component is
  // never destroyed and closing it used to leave the camera light on.
  //
  // `suspend`/`resume`, not `stop` — this signal also drops on a tab switch, and releasing the
  // device without discarding the user's intent is exactly the pair's purpose. `untracked` keeps
  // the camera's own state out of this effect's dependencies; these lines are the write side.
  effect(() => {
    const enabled = scanner.enabled();
    untracked(() => (enabled ? void scanner.camera.resume() : scanner.camera.suspend()));
  });

  inject(DestroyRef).onDestroy(() => scanner.destroy());
  return scanner;
}

class ScannerHandle implements Scanner, KeyboardScanTarget {
  readonly enabled: Signal<boolean>;
  readonly intercept: boolean;
  readonly camera: ScannerCameraHandle;

  /** Codes queued or in flight. `busy` is derived rather than a second signal kept in step by hand. */
  readonly #pending = signal(0);
  readonly busy = computed(() => this.#pending() > 0);

  /**
   * Last-accepted time per code, rather than one "last code".
   *
   * Two labels in the camera's view decode alternately, so a single slot would flip A→B→A and let
   * both through on every pass — the repeat suppression would quietly do nothing in the one case
   * it exists for.
   */
  readonly #acceptedAt = new Map<string, number>();
  readonly #unregister: () => void;
  #queue: Promise<unknown> = Promise.resolve();

  constructor(
    private readonly options: ScannerOptions,
    hub: ScannerHub,
    detector: CameraDetector,
  ) {
    this.enabled = options.enabled ?? ALWAYS;
    this.intercept = options.intercept ?? false;
    this.camera = new ScannerCameraHandle(detector, (raw) => {
      const code = extractScanCode(raw);
      if (code) this.accept(code);
    });
    this.#unregister = hub.register(this);
  }

  /**
   * Entry point for both readers: the keyboard hub and the camera.
   *
   * Gated because the camera bypasses the hub and can still emit in the gap before the effect
   * suspends it.
   */
  accept(code: string): void {
    if (!this.enabled()) return;

    const now = Date.now();
    // Prune first, so a kiosk left running for a day does not accumulate a code per product.
    for (const [value, at] of this.#acceptedAt) {
      if (now - at > REPEAT_COOLDOWN_MS) this.#acceptedAt.delete(value);
    }
    if (this.#acceptedAt.has(code)) return;
    this.#acceptedAt.set(code, now);
    this.#run(code, 'reader');
  }

  submit(raw: string): boolean {
    const code = extractScanCode(raw);
    if (!code || code.length < PRODUCT_CODE_MIN_LENGTH) return false;
    this.#run(code, 'typed');
    return true;
  }

  destroy(): void {
    this.#unregister();
    this.camera.stop();
  }

  #run(code: string, source: ScanSource): void {
    this.#pending.update((n) => n + 1);
    this.#queue = this.#queue
      // A handler that throws must not stall every scan behind it; it already owns its own
      // reporting, and the HTTP interceptor toasts what it does not.
      .then(() => this.options.handle(code, source))
      .catch(() => undefined)
      .finally(() => this.#pending.update((n) => n - 1));
  }
}

class ScannerCameraHandle implements ScannerCamera {
  readonly #active = signal(false);
  readonly active = this.#active.asReadonly();
  readonly stream: Signal<MediaStream | null>;
  readonly error: Signal<string | null>;

  #subscription?: Subscription;
  /** `toggle` is bound to a button and awaits hardware; a double tap must not open two cameras. */
  #toggling = false;

  constructor(
    private readonly detector: CameraDetector,
    private readonly onValue: (raw: string) => void,
  ) {
    this.stream = detector.stream;
    this.error = detector.error;
  }

  async toggle(): Promise<void> {
    if (this.#toggling) return;
    this.#toggling = true;
    try {
      if (this.#active()) {
        this.stop();
        return;
      }
      if (await this.detector.open()) this.#active.set(true);
    } finally {
      this.#toggling = false;
    }
  }

  attach(video: HTMLVideoElement): void {
    if (this.#subscription) return;
    this.#subscription = this.detector.detect$(video).subscribe({
      next: this.onValue,
      error: () => this.stop(),
    });
  }

  suspend(): void {
    // The detector is a root singleton — never release hardware this handle does not hold.
    if (!this.#active()) return;
    this.#subscription?.unsubscribe();
    this.#subscription = undefined;
    this.detector.stop();
  }

  async resume(): Promise<void> {
    if (!this.#active()) return;
    if (!(await this.detector.open())) this.stop();
  }

  stop(): void {
    this.suspend();
    this.#active.set(false);
  }
}
