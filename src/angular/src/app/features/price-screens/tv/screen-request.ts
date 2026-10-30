import { SESSIONLESS, suppressErrors } from '@core/interceptors';

/**
 * The options every request a TV makes goes out with.
 *
 * <p><b>Not the staff session.</b> A TV calls under its own screen cookie, so a 401 means "not paired"
 * and the TV answers it with its pairing code — {@link SESSIONLESS} keeps the app from logging anyone
 * out, which would send the page to /login.</p>
 *
 * <p><b>`'all'`:</b> the TV shows its own states; no dialog or toast belongs on a store window.</p>
 */
export function screenRequest() {
  return { context: suppressErrors('all').context.set(SESSIONLESS, true) };
}
