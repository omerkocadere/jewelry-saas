import { environment } from '@environments/environment';

/**
 * Opens an SSE stream against an app route such as `/api/Notifications/stream`.
 *
 * `EventSource` is a native browser API — it never passes through `HttpClient`, so neither the
 * generated client nor `apiBaseUrlInterceptor` applies and the origin has to be composed by hand.
 * That is the one thing every SSE caller has to remember, so it is remembered here rather than at
 * each stream. `withCredentials` because every one of these routes is cookie-authenticated.
 *
 * The caller owns the returned `EventSource` and must `close()` it.
 */
export function openSseStream(path: string): EventSource {
  return new EventSource(`${environment.apiUrl}${path}`, { withCredentials: true });
}

/**
 * SSE frames arrive as raw JSON strings. A malformed frame must not throw out of the listener,
 * so it degrades to `null` and the caller skips that event.
 */
export function parseSseData<T>(event: MessageEvent<string>): T | null {
  try {
    return JSON.parse(event.data) as T;
  } catch {
    return null;
  }
}

/** The first reconnect waits this long. */
const FIRST_RETRY_MS = 5_000;
/** Repeated failures double the wait (10 s, 20 s) but never past this — a reconnect-spam guard. */
const MAX_RETRY_MS = 30_000;

/** A stream's reconnect schedule — see {@link sseBackoff}. */
export interface SseBackoff {
  /** How long to wait before the next attempt; each call doubles the wait after it, up to the cap. */
  next(): number;
  /** Back to the first wait. */
  reset(): void;
}

/**
 * How an SSE stream waits before reconnecting: five seconds, doubling on every failure up to thirty,
 * and back to five once a stream opens.
 *
 * <p>Every caller closes the `EventSource` on `error` and reconnects on this schedule rather than the
 * browser's, which retries every few seconds forever. Reset on `open`, not on the first message: an
 * open stream is the line being back, and a quiet one may say nothing for a while.</p>
 */
export function sseBackoff(): SseBackoff {
  let wait = FIRST_RETRY_MS;

  return {
    next() {
      const current = wait;
      wait = Math.min(wait * 2, MAX_RETRY_MS);
      return current;
    },
    reset() {
      wait = FIRST_RETRY_MS;
    },
  };
}
