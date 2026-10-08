import { HttpContext, HttpContextToken } from '@angular/common/http';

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
 * The request options for a call whose failure the caller reports itself.
 *
 * The division of labour it encodes: the global interceptor is the default reporter for every
 * failed request — a screen never writes error plumbing just to get a toast. But a request whose
 * failure the screen already shows — an `<app-load-error>` panel with its retry, a lookup where "not
 * found" is the answer — claims that failure here, or the user gets it twice: once from the panel,
 * once from a toast the panel made redundant. Everything without an inline error state passes
 * nothing and keeps the toast.
 *
 * ```ts
 * stream: () => this.api.getBankAccounts(suppressErrors()),
 * fetch: (params) => this.api.getCounterparties(params, suppressErrors()),
 * ```
 */
export const suppressErrors = (level: Exclude<ErrorSuppression, 'none'> = 'all') => ({
  context: new HttpContext().set(SUPPRESS_ERRORS, level),
});

/**
 * A request not made under the staff session — a paired TV's, sent under its own screen cookie.
 *
 * A 401 there answers the request, not the session: the TV shows its pairing code, and
 * `authInterceptor` must not log anyone out — on a TV there is nobody to log out, and logging out
 * sends the page to /login. The caller that sets it owns what a refusal means.
 */
export const SESSIONLESS = new HttpContextToken<boolean>(() => false);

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
