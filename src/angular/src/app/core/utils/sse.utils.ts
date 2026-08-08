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
