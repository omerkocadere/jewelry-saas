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
