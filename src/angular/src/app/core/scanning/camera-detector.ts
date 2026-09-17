import { computed, inject, InjectionToken, isDevMode, signal, Service } from '@angular/core';
import { CameraManager } from '@core/media';
import { BarcodeDetector } from 'barcode-detector/ponyfill';
import {
  catchError,
  defer,
  EMPTY,
  exhaustMap,
  filter,
  from,
  interval,
  mergeMap,
  Observable,
  tap,
} from 'rxjs';

/** Detection cadence. Fast enough to feel instant, slow enough to leave the main thread alone. */
const TICK_MS = 200;

/**
 * Consecutive failures tolerated before the stream gives up. Isolated failures are normal — a
 * blurred frame, a half-decoded symbol — so the counter resets on the first success.
 */
const MAX_CONSECUTIVE_ERRORS = 10;

/**
 * Builds the decoder {@link CameraDetector} reads frames with. Injecting it builds nothing — the
 * service calls it on first use, for the reason given on `#detector`.
 *
 * A token rather than a `new` inside the service so a spec hands in a fake through TestBed. The
 * module-mock alternative, `vi.mock('barcode-detector/ponyfill')`, depends on which spec file a
 * test worker happened to run first; `camera-detector.spec.ts` says why.
 */
export const BARCODE_DETECTOR_FACTORY = new InjectionToken<() => Pick<BarcodeDetector, 'detect'>>(
  'BARCODE_DETECTOR_FACTORY',
  {
    factory: () => () =>
      new BarcodeDetector({ formats: ['qr_code', 'code_128', 'ean_13', 'ean_8', 'data_matrix'] }),
  },
);

/**
 * Reads barcodes out of a live `<video>`, and nothing else.
 *
 * Camera hardware belongs to {@link CameraManager} (which also serves photo capture); deciding what
 * a decoded value *means* belongs to `Scanner`. This is only the decoder in between, so it emits
 * every value it sees, repeats included — suppressing repeats is `Scanner`'s job, and doing it here
 * as well would put the same rule in two places with two constants to keep in step.
 *
 * The ZXing WASM binary is fetched once from jsDelivr and cached by the browser. For an
 * offline kiosk, override the path via `prepareZXingModule()`.
 */
@Service()
export class CameraDetector {
  readonly #camera = inject(CameraManager);
  readonly #createDetector = inject(BARCODE_DETECTOR_FACTORY);
  /** i18n key for a detector failure, as opposed to a camera-hardware failure. */
  readonly #detectionError = signal<string | null>(null);

  /**
   * Built on the first {@link open}, then reused across subscriptions — the WASM module is already a
   * singleton inside the ponyfill, so holding the detector only avoids re-registering formats.
   *
   * Not a field initializer, which is what it used to be. `new BarcodeDetector()` is not inert: its
   * constructor calls `prepareZXingModule({ fireImmediately: true })`, which fetches
   * `zxing_reader.wasm` — **1.04 MB**, cross-origin from jsDelivr — and swallows the failure. As a
   * field it ran when the service was constructed, and `injectScanner` injects this service whether
   * or not the screen has a camera, so every reader-only surface paid for it: the product list, the
   * product detail drawer, and through that the trash and the inventory report. Creating it in
   * `open()` puts the download behind the camera button, where it overlaps the permission prompt.
   */
  #detector?: Pick<BarcodeDetector, 'detect'>;

  /** The active MediaStream, for `<video [srcObject]>`. */
  readonly stream = this.#camera.stream;

  /** i18n key for the current failure — hardware or detector — cleared when {@link open} retries. */
  readonly error = computed(() => this.#camera.error() ?? this.#detectionError());

  /** Opens the rear-facing camera. Returns true on success. */
  async open(): Promise<boolean> {
    this.#detectionError.set(null);
    this.#ensureDetector();
    return this.#camera.start();
  }

  /** Releases the camera. Unsubscribing from {@link detect$} alone does not. */
  stop(): void {
    // Deliberately does not clear `#detectionError`: this is the path a detection failure takes
    // out — `attach` subscribes with `error: () => this.stop()` — so clearing here would wipe the
    // message on its way to the banner. `open()` clears it when a surface tries again.
    this.#camera.stop();
  }

  #ensureDetector(): Pick<BarcodeDetector, 'detect'> {
    this.#detector ??= this.#createDetector();
    return this.#detector;
  }

  /**
   * Emits raw decoded values from a playing `<video>`.
   *
   * `exhaustMap` drops ticks while a `detect()` call is still running: on a slow device a call can
   * outlast the interval, and overlapping calls would race on the same frame for no gain.
   */
  detect$(video: HTMLVideoElement): Observable<string> {
    // `defer` so the error counter is built per *subscription*. A stored stream that is
    // resubscribed — a stop/start cycle — would otherwise inherit the previous run's count and
    // could trip the threshold on its first tick.
    return defer(() => {
      let consecutiveErrors = 0;
      // `open()` always runs first — `ScannerCameraHandle` only attaches once the camera is live.
      const detector = this.#ensureDetector();

      return interval(TICK_MS).pipe(
        filter(() => video.readyState >= HTMLMediaElement.HAVE_ENOUGH_DATA),
        exhaustMap(() =>
          from(detector.detect(video)).pipe(
            tap(() => (consecutiveErrors = 0)),
            catchError((err: unknown) => {
              if (isDevMode()) console.error('[Camera] detection error:', err);
              if (++consecutiveErrors >= MAX_CONSECUTIVE_ERRORS) {
                this.#detectionError.set('camera.error');
                throw new Error('Barcode detection failed repeatedly');
              }
              return EMPTY; // transient — skip this tick, try again on the next
            }),
          ),
        ),
        // Every value in the frame, not just the first — two labels in view is exactly what
        // `Scanner`'s per-code cooldown is for.
        mergeMap((barcodes) =>
          barcodes.map((b) => b.rawValue).filter((value): value is string => !!value),
        ),
      );
    });
  }
}
