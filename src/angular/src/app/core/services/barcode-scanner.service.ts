import { Injectable, Signal } from '@angular/core';
import { filter, fromEvent, map, Observable, scan, tap } from 'rxjs';

/**
 * Extracts the 10-char alphanumeric product short-code from raw scanner output.
 * Short-codes always appear at the end — handles both full URLs and bare codes:
 *   - Full URL:  https://kuyumsmart.com/p/pnyndfn3yq
 *   - or:  https://kuyumsmart.com/product/pnyndfn3yq
 *   - Bare code: pnyndfn3yq
 */
function extractShortCode(raw: string): string | null {
  const code = raw.slice(-10);
  return /^[a-zA-Z0-9]{10}$/.test(code) ? code : null;
}

interface ScannerState {
  buf: string;
  code: string | null;
}

/**
 * Produces a stream of validated product short-codes from a HID barcode scanner
 * (rapid single-char keydown events terminated by Enter).
 *
 * Call scans$() once per component inside an injection context and pipe the
 * result through takeUntilDestroyed() to clean up on component destroy.
 *
 * @param captureInterceptAll  true  → capture phase; all non-Escape keystrokes are
 *                                     swallowed before reaching child elements.
 *                                     Use in full-screen kiosk mode.
 *                             false → bubble phase, passive (default). Safe to use
 *                                     alongside other interactive UI elements.
 * @param active               Optional signal guard. When its value is false,
 *                             keystrokes are ignored. Safe to pass a computed()
 *                             signal that reads other signals.
 */
@Injectable({ providedIn: 'root' })
export class BarcodeScannerService {
  scans$(captureInterceptAll = false, active?: Signal<boolean>): Observable<string> {
    const initial: ScannerState = { buf: '', code: null };

    const source$ = captureInterceptAll
      ? fromEvent<KeyboardEvent>(document, 'keydown', { capture: true })
      : fromEvent<KeyboardEvent>(document, 'keydown');

    return source$.pipe(
      tap((e) => {
        // Always let Escape through so PrimeNG drawers and dialogs can close themselves.
        if (captureInterceptAll && e.key !== 'Escape') {
          e.stopPropagation();
          e.preventDefault();
        }
      }),
      // Pure accumulation — no external mutable state.
      scan((state: ScannerState, e: KeyboardEvent): ScannerState => {
        if (active?.() === false) return initial;
        if (e.key === 'Enter') return { buf: '', code: extractShortCode(state.buf.trim()) };
        if (e.key.length === 1) return { buf: state.buf + e.key, code: null };
        return { ...state, code: null };
      }, initial),
      filter((state): state is { buf: string; code: string } => state.code !== null),
      map((state) => state.code),
    );
  }
}
