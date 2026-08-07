/**
 * Longest value worth sending to the lookup — `CustomBarcode`, the widest of the three columns
 * `ScanProductQuery` can match, is `nvarchar(50)`. Not `Product.Code`, which is 20: a scan may carry
 * any of the three and this gate cannot tell which yet.
 */
const MAX_CODE_LENGTH = 50;

/**
 * Shortest value a keyboard burst is allowed to produce.
 *
 * A physical reader *is* a keyboard, so on a scan surface every keystroke looks like a scan:
 * pressing `a` then Enter used to fire a real `GET /api/Products/scan/a`. Length is what separates
 * the two. No symbology we decode encodes a single character, and the shortest code the system can
 * mint is a ShortCode, whose configured floor is 4 (`ShortCodeOptions.MinLength` is
 * `[Range(4, 20)]`, currently 5).
 *
 * Deliberately **not** a timing heuristic. Telling a reader from a human by inter-key gaps would
 * reject a slow reader on a busy page, and a silently rejected scan is far worse than a wasted
 * lookup. Typed entry never passes through this gate at all — {@link Scanner.submit} skips it,
 * because a user pressing Enter on a field they filled in is not a guess.
 */
export const MIN_KEYBOARD_CODE_LENGTH = 4;

/**
 * Turns whatever a reader or a keyboard produced into a lookup code, or `null` if it is not one.
 *
 * Two shapes arrive here:
 * - a QR code carrying a product URL — `https://app.kuyumsmart.com.tr/p/ab12c` → `ab12c`
 * - a plain code from a HID reader or typed by hand — `YZK-00003` → `YZK-00003`
 *
 * Which *kind* of code it is — ShortCode, CustomBarcode or product Code — is the backend's call:
 * `ScanProductQuery` decides by Sqids round-trip. Nothing here guesses.
 *
 * By hand rather than through `safeParseUrl`, and not for the obvious reason: that helper takes a
 * base defaulting to `location.origin`, so it would resolve a bare `ABC/123` too and give the same
 * answer on every input tested here. It would also make a pure string function depend on ambient
 * `location`, which is what keeps this one testable and callable from anywhere.
 */
export function extractScanCode(raw: string): string | null {
  // Query and hash go first, unconditionally: no code contains `?` or `#`, so anything from there on
  // is tracking a QR generator added, whether or not the value also has a path.
  const trimmed = raw.trim();
  const queryOrHash = trimmed.search(/[?#]/);
  const value = queryOrHash === -1 ? trimmed : trimmed.slice(0, queryOrHash);

  // What is left with no `/` is already the code — most scans take this branch and touch nothing else.
  const code = value.includes('/') ? lastPathSegment(value) : value;
  return code.length > 0 && code.length <= MAX_CODE_LENGTH ? code : null;
}

/**
 * The last non-empty path segment, ignoring the scheme and the authority.
 *
 * Two `replace()` calls used to do this — `/[?#].*$/` then `/\/+$/`. Both anchor a quantifier to the
 * end of the string, which is the shape that backtracks; a single `indexOf` pass says the same thing
 * in linear time, and the trailing-slash case falls out of skipping empty segments.
 *
 * Dropping the authority is a fix, not a port: the old version took the last segment of the whole
 * string, so a QR carrying nothing but an origin returned `app.kuyumsmart.com.tr` and sent it to the
 * lookup as a product code. A host is not a code, and this function's contract is `null`.
 */
function lastPathSegment(value: string): string {
  let path = value;
  const schemeEnd = value.indexOf('://');
  if (schemeEnd !== -1) {
    const pathStart = value.indexOf('/', schemeEnd + 3);
    path = pathStart === -1 ? '' : value.slice(pathStart);
  }

  return path.split('/').findLast(Boolean) ?? '';
}
