import { computed, Injectable, signal } from '@angular/core';
import { debounceTime, filter, fromEvent, map, merge, Observable, scan, share, tap } from 'rxjs';

const BUFFER_TIMEOUT_MS = 3000;

export interface BarcodeScanOptions {
  /**
   * Whether to intercept keystrokes at the capture phase (before they reach any child element).
   *
   * false (default) — used in product-detail: keystrokes reach input fields and buttons
   *   normally; scanner only observes them in the background (bubble phase).
   *
   * true — used in kiosk: scanner grabs every keystroke first via stopPropagation +
   *   preventDefault, so nothing else in the page receives keyboard input. Safe in
   *   kiosk because there are no interactive inputs on screen.
   */
  intercept?: boolean;
}

/**
 * Extracts a scannable code from raw barcode/QR scanner input.
 *
 * Handles two input shapes:
 * - Full URLs from QR codes: "https://…/p/ab12c" → "ab12c"
 * - Plain codes from HID barcode scanners: "AB-12345" → "AB-12345"
 *
 * The backend's ScanProductQuery discriminates between ShortCodes and
 * CustomBarcodes using round-trip Sqids validation — no client-side
 * filtering needed beyond basic length/empty checks.
 */
export function extractBarcode(raw: string): string | null {
  const trimmed = raw.trim();
  // Support both full URLs (QR code scans: "https://…/p/ab12c") and plain codes (HID barcode: "AB-12345").
  // Strip query strings and hash fragments first, then trailing slashes, then extract the last
  // path segment. Plain codes (no '/') are used directly.
  const code = trimmed.includes('/')
    ? (trimmed
        .replace(/[?#].*$/, '')
        .replace(/\/+$/, '')
        .split('/')
        .pop() ?? '')
    : trimmed;
  // Accept any non-empty string up to 50 chars (DB column max length).
  return code.length > 0 && code.length <= 50 ? code : null;
}

@Injectable({ providedIn: 'root' })
export class BarcodeScannerService {
  /**
   * Reference-counted pause state. Multiple callers (e.g. ProductListComponent and
   * ProductDetailComponent) can independently pause the scanner; the scanner resumes
   * only when ALL callers have released their pause (count reaches 0).
   *
   * Each call to pause() must be paired with exactly one call to resume().
   * Angular effect onCleanup() guarantees this pairing automatically.
   */
  readonly #pauseCount = signal(0);
  readonly paused = computed(() => this.#pauseCount() > 0);

  pause(): void {
    this.#pauseCount.update((n) => n + 1);
  }

  resume(): void {
    this.#pauseCount.update((n) => Math.max(0, n - 1));
  }

  scans$({ intercept = false }: BarcodeScanOptions = {}): Observable<string> {
    // share() makes keydown$ multicast: both reset$ below and the final merge() share
    // a single addEventListener on document. Without it, two separate listeners would
    // fire on every keystroke.
    const keydown$ = fromEvent<KeyboardEvent>(document, 'keydown', { capture: intercept }).pipe(
      // In non-intercept mode (product-list, product-detail), ignore keystrokes that originate
      // from interactive input elements. Without this filter, typing in the search box and
      // pressing Enter would flush the barcode buffer and spuriously open the product detail.
      filter((e) => {
        if (this.paused()) return false;
        if (intercept) return true;
        if (!(e.target instanceof HTMLElement)) return true;
        const target = e.target;
        return (
          !['INPUT', 'TEXTAREA', 'SELECT'].includes(target.tagName) && !target.isContentEditable
        );
      }),
      tap((e) => {
        if (intercept && e.key !== 'Escape') {
          e.stopPropagation();
          e.preventDefault();
        }
      }),
      share(),
    );

    // debounceTime resets its timer on every new keystroke. If no Enter arrives within
    // BUFFER_TIMEOUT_MS ms after the last key, it emits null → scan() clears the buffer.
    // This prevents stale partial codes from accumulating if a scan is interrupted.
    const reset$ = keydown$.pipe(
      debounceTime(BUFFER_TIMEOUT_MS),
      map((): null => null),
    );

    // merge() combines two streams into one. scan() receives either a KeyboardEvent
    // (normal keystroke) or null (timeout reset) and updates the accumulator accordingly.
    return merge(keydown$, reset$).pipe(
      scan(
        (state: { buf: string; code: string | null }, e: KeyboardEvent | null) => {
          if (e === null) return { buf: '', code: null };
          if (e.key === 'Enter') return { buf: '', code: extractBarcode(state.buf.trim()) };
          if (e.key.length === 1)
            return { buf: state.buf.length < 50 ? state.buf + e.key : state.buf, code: null };
          return { ...state, code: null };
        },
        { buf: '', code: null },
      ),
      filter((s): s is { buf: string; code: string } => s.code !== null),
      map((s) => s.code),
    );
  }
}
