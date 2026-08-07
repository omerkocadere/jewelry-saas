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

/**
 * How long a request may go **silent** before {@link timeoutInterceptor} fails it. `0` disables it.
 *
 * Two minutes of nothing at all, not two minutes in total: the clock restarts on every emission, so
 * a slow upload reporting progress is never cut off.
 *
 * The number is measured, not conventional. Creating a product with the maximum five images (4.6 MB
 * each) takes **25–28s over loopback** — roughly 5s fixed plus 4.5s per image, all of it spent
 * server-side writing to S3 *after* the body has arrived, so upload progress cannot reset the clock
 * and the whole stretch is one silent window. An earlier 30s ceiling therefore sat *below* a routine
 * save and would have fired on real work. 120s leaves ~4x headroom for production hardware and S3
 * latency. Re-measure before lowering it; nothing here is guesswork.
 */
export const REQUEST_TIMEOUT_MS = new HttpContextToken<number>(() => 120_000);
