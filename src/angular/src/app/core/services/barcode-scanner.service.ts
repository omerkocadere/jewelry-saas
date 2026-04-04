import { Injectable } from '@angular/core';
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

export function extractShortCode(raw: string): string | null {
  const trimmed = raw.trim();
  // Support both full URLs (QR code scans: "https://…/p/ab12c") and plain codes (HID barcode: "ab12c").
  // Strip query strings and hash fragments first, then trailing slashes, then extract the last
  // path segment. Plain codes (no '/') are used directly.
  // Using slice(-5) was wrong for variable-length Sqids output (MinLength=5 is a minimum, not fixed).
  const segment = trimmed.includes('/')
    ? (trimmed
        .replace(/[?#].*$/, '')
        .replace(/\/+$/, '')
        .split('/')
        .pop() ?? '')
    : trimmed;
  const code = segment.toLowerCase();
  // MinLength is configurable (default 5); MaxLength matches the DB column constraint (50).
  return /^[a-z0-9]{5,50}$/.test(code) ? code : null;
}

@Injectable({ providedIn: 'root' })
export class BarcodeScannerService {
  scans$({ intercept = false }: BarcodeScanOptions = {}): Observable<string> {
    // share() makes keydown$ multicast: both reset$ below and the final merge() share
    // a single addEventListener on document. Without it, two separate listeners would
    // fire on every keystroke.
    const keydown$ = fromEvent<KeyboardEvent>(document, 'keydown', { capture: intercept }).pipe(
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
          if (e.key === 'Enter') return { buf: '', code: extractShortCode(state.buf.trim()) };
          if (e.key.length === 1) return { buf: state.buf + e.key, code: null };
          return { ...state, code: null };
        },
        { buf: '', code: null },
      ),
      filter((s): s is { buf: string; code: string } => s.code !== null),
      map((s) => s.code),
    );
  }
}
