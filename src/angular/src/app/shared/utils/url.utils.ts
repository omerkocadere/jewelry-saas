/**
 * Resolves a URL string (relative or absolute) against a base, returning `null` instead of
 * throwing when the value is malformed — callers treat a bad URL as "not a match" rather than
 * letting a parse error crash request handling.
 */
export function safeParseUrl(url: string, base: string = location.origin): URL | null {
  try {
    return new URL(url, base);
  } catch {
    return null;
  }
}
