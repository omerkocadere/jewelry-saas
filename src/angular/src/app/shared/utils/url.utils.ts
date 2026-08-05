/**
 * Resolves a URL string (relative or absolute) against a base, returning `null` instead of
 * throwing when the value is malformed — callers treat a bad URL as "not a match" rather than
 * letting a parse error crash request handling.
 *
 * The default base is read with `?.` rather than as a bare `location`: a default parameter is
 * evaluated on every call, before the `try` below is entered, so outside a browser a bare global
 * would throw a ReferenceError this function could not catch. Callers resolve it at module scope
 * (auth.interceptor), where that would take the whole bundle down rather than one request.
 *
 * Not `URL.parse()`, which has exactly this contract: it needs Chrome/Firefox 126 and Safari 18,
 * while our browserslist target resolves to Chrome/Firefox 119 and Safari 17. Swap it in once the
 * floor moves.
 */
export function safeParseUrl(url: string, base = globalThis.location?.origin): URL | null {
  try {
    return new URL(url, base);
  } catch {
    return null;
  }
}
