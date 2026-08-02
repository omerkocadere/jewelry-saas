import { computed, inject, isDevMode, signal, Service } from '@angular/core';
import { extractBarcode } from '@core/hardware';
import { BarcodeDetector } from 'barcode-detector/ponyfill';
import {
  catchError,
  defer,
  EMPTY,
  exhaustMap,
  filter,
  from,
  interval,
  map,
  Observable,
  tap,
} from 'rxjs';
import { CameraManager } from './camera-manager';

/**
 * Camera-based barcode scanner using the BarcodeDetector API
 * with ZXing WASM polyfill for cross-browser support.
 *
 * Responsibilities: ONLY barcode detection.
 * Camera lifecycle (open/stop/stream/error) is delegated to CameraService.
 *
 * Flow:
 * 1. open()  → delegates to CameraService.start()
 * 2. scan()  → runs detection loop on a <video>, emits raw barcode values
 * 3. stop()  → delegates to CameraService.stop()
 *
 * The ZXing WASM binary is fetched once from jsDelivr CDN and cached by the browser.
 * For offline/air-gapped kiosks, override the WASM path via prepareZXingModule().
 */
@Service()
export class CameraScanner {
  private readonly camera = inject(CameraManager);

  /** i18n key for the current error (hardware or detection), if any. */
  readonly #detectionError = signal<string | null>(null);
  /**
   * Reused across scan() subscriptions. The ZXing WASM is already a singleton
   * in the ponyfill; keeping the detector instance avoids re-registering formats
   * on each scan restart (e.g. after drawer close).
   */
  readonly #detector = new BarcodeDetector({
    formats: ['qr_code', 'code_128', 'ean_13', 'ean_8', 'data_matrix'],
  });

  /** The active MediaStream, bound to <video [srcObject]>. */
  readonly stream = this.camera.stream;
  /**
   * i18n key for the current error, if any.
   * Merges hardware camera errors (from CameraService) and detection errors.
   * Cleared automatically when the user retries by calling open().
   */
  readonly error = computed(() => this.camera.error() ?? this.#detectionError());

  /** Opens the rear-facing camera. Returns true on success. */
  async open(): Promise<boolean> {
    this.#detectionError.set(null); // clear any previous detection error on retry
    return this.camera.start();
  }

  /**
   * Runs continuous barcode detection on a playing `<video>` element.
   * Emits raw decoded barcode values (not short-code-extracted).
   *
   * Detection runs at ~5 fps via `interval` + `exhaustMap`, which drops ticks while a
   * `detect()` call is still in flight instead of firing overlapping ones. A 2-second
   * cooldown suppresses duplicate emissions of the same barcode value.
   *
   * Unsubscribing stops the detection loop but NOT the camera —
   * call `stop()` to release the camera.
   */
  scan(video: HTMLVideoElement): Observable<string> {
    const COOLDOWN_MS = 2000;
    const MAX_CONSECUTIVE_ERRORS = 10;

    // `defer` so the cooldown map and the error counter are built per *subscription*, not per
    // `scan()` call. Without it a stored stream that is resubscribed — a stop/start cycle, a
    // `retry()` — would inherit the previous run's counter and could trip the error threshold on
    // its first tick, or swallow a legitimate re-scan of a barcode read seconds earlier.
    return defer(() => {
      /**
       * Per-barcode cooldown map. Tracks the last emission time for each raw value
       * independently so that two different barcodes in frame cannot cause an A→B→A
       * flip-flop by alternating which one appears first in the detector results.
       */
      const recentScans = new Map<string, number>();
      let consecutiveErrors = 0;

      return interval(200).pipe(
        filter(() => video.readyState >= HTMLMediaElement.HAVE_ENOUGH_DATA),
        // exhaustMap drops ticks while the previous detect() call is still in flight —
        // detect() can take longer than the 200ms interval on slower devices, and firing
        // overlapping detect() calls would race on the same video frame for no benefit.
        exhaustMap(() =>
          from(this.#detector.detect(video)).pipe(
            tap(() => {
              consecutiveErrors = 0;
            }),
            catchError((err: unknown) => {
              if (isDevMode()) console.error('[Camera] detection error:', err);
              if (++consecutiveErrors >= MAX_CONSECUTIVE_ERRORS) {
                this.#detectionError.set('camera.error');
                throw new Error('Barcode detection failed repeatedly');
              }
              return EMPTY; // transient failure — skip this tick, retry on the next interval
            }),
          ),
        ),
        map((barcodes) => {
          const now = Date.now();
          // Prune stale cooldown entries to prevent unbounded map growth
          // in long-running kiosk sessions.
          for (const [value, ts] of recentScans) {
            if (now - ts > COOLDOWN_MS) recentScans.delete(value);
          }
          if (isDevMode() && barcodes.length > 0) {
            console.log(
              `[Camera] detected [${new Date().toISOString()}]:`,
              barcodes.map((b) => b.rawValue),
            );
          }
          for (const { rawValue } of barcodes) {
            if (rawValue && now - (recentScans.get(rawValue) ?? 0) > COOLDOWN_MS) {
              recentScans.set(rawValue, now);
              return rawValue;
            }
          }
          return null;
        }),
        filter((value): value is string => value !== null),
      );
    });
  }

  /**
   * Convenience wrapper over `scan()` that extracts and filters barcodes.
   * Emits only valid, URL-stripped short codes — identical to the pipe
   * that was previously duplicated in every consuming component.
   */
  scanBarcodes$(video: HTMLVideoElement): Observable<string> {
    return this.scan(video).pipe(
      map(extractBarcode),
      filter((code): code is string => code !== null),
    );
  }

  /** Stops the camera and releases all media tracks. */
  stop(): void {
    this.camera.stop();
  }
}
