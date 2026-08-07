import { describe, expect, it } from 'vitest';
import { extractScanCode } from './scan-code';

/**
 * The parsing behind every scan, covered directly rather than only through `Scanner`. It was
 * rewritten off two backtracking regexes, and the trailing-slash and query-string cases are exactly
 * the ones that silently returned an empty segment when the shape was wrong.
 */
describe('extractScanCode', () => {
  it('passes a plain code straight through', () => {
    expect(extractScanCode('YZK-00003')).toBe('YZK-00003');
    expect(extractScanCode('  YZK-00003  ')).toBe('YZK-00003');
  });

  it('takes the last path segment of a product URL', () => {
    expect(extractScanCode('https://app.kuyumsmart.com.tr/p/ab12c')).toBe('ab12c');
  });

  it('ignores a trailing slash, a query string and a hash', () => {
    expect(extractScanCode('https://app.kuyumsmart.com.tr/p/ab12c/')).toBe('ab12c');
    expect(extractScanCode('https://app.kuyumsmart.com.tr/p/ab12c///')).toBe('ab12c');
    expect(extractScanCode('https://app.kuyumsmart.com.tr/p/ab12c?utm=qr')).toBe('ab12c');
    expect(extractScanCode('https://app.kuyumsmart.com.tr/p/ab12c#top')).toBe('ab12c');
    expect(extractScanCode('https://app.kuyumsmart.com.tr/p/ab12c/?utm=qr')).toBe('ab12c');
  });

  it('handles a bare path with no scheme', () => {
    expect(extractScanCode('p/ab12c')).toBe('ab12c');
  });

  it('strips a query string even when there is no path to walk', () => {
    expect(extractScanCode('ab12c?utm=qr')).toBe('ab12c');
    expect(extractScanCode('ab12c#top')).toBe('ab12c');
  });

  it('rejects anything that leaves no code behind', () => {
    expect(extractScanCode('')).toBeNull();
    expect(extractScanCode('   ')).toBeNull();
    expect(extractScanCode('/')).toBeNull();
    expect(extractScanCode('?utm=qr')).toBeNull();
  });

  it('never mistakes a host for a code', () => {
    // A QR carrying only an origin used to return `app.kuyumsmart.com.tr` and look it up.
    expect(extractScanCode('https://app.kuyumsmart.com.tr/')).toBeNull();
    expect(extractScanCode('https://app.kuyumsmart.com.tr')).toBeNull();
    expect(extractScanCode('https://app.kuyumsmart.com.tr/?utm=qr')).toBeNull();
  });

  it('rejects a value longer than the widest column it could match', () => {
    // `CustomBarcode` is nvarchar(50) — 50 is the last accepted length.
    expect(extractScanCode('x'.repeat(50))).toBe('x'.repeat(50));
    expect(extractScanCode('x'.repeat(51))).toBeNull();
  });
});
