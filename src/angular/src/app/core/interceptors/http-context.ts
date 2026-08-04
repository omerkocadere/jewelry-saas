import { HttpContextToken } from '@angular/common/http';

/**
 * How much of {@link errorInterceptor}'s default reporting a request opts out of. Ascending
 * severity — each level silences everything the one before it does, plus more:
 *
 * - `'none'` (default) — report everything.
 * - `'fields'` — the caller renders field messages itself; a 400 naming fields is not toasted,
 *   everything else still reports. `submitToApi` sets this.
 * - `'all'` — the caller owns every outcome; nothing is ever reported. The startup session probe's
 *   401 ("no cookie yet") is the canonical case.
 */
export type ErrorSuppression = 'none' | 'fields' | 'all';

export const SUPPRESS_ERRORS = new HttpContextToken<ErrorSuppression>(() => 'none');
