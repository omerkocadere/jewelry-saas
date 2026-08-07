import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { injectScanner, type ScannerOptions, type ScanSource } from './scanner';

// A detector is built with every Scanner but never opened here; the real one reaches for a ZXing
// WASM binary on a CDN just by existing.
vi.mock('barcode-detector/ponyfill', () => ({
  BarcodeDetector: class {
    detect = vi.fn();
  },
}));

/** Types a code the way a HID reader does — character by character, then Enter. */
function scan(code: string, target: EventTarget = document): void {
  for (const char of code) {
    target.dispatchEvent(new KeyboardEvent('keydown', { key: char, bubbles: true }));
  }
  target.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
}

const flush = (): Promise<void> => new Promise((resolve) => setTimeout(resolve, 0));

/** A scanner plus the codes its handler was given, in order, and where each came from. */
function make(options: Partial<ScannerOptions> = {}) {
  const codes: string[] = [];
  const sources: ScanSource[] = [];
  const scanner = TestBed.runInInjectionContext(() =>
    injectScanner({
      handle: (code, source) => {
        codes.push(code);
        sources.push(source);
        return options.handle?.(code, source);
      },
      enabled: options.enabled,
      intercept: options.intercept,
    }),
  );
  return { scanner, codes, sources };
}

describe('injectScanner', () => {
  beforeEach(() => TestBed.configureTestingModule({}));

  it('accepts a scanned code', async () => {
    const { codes } = make();
    scan('YZK-00003');
    await flush();
    expect(codes).toEqual(['YZK-00003']);
  });

  it('ignores a single keypress followed by Enter', async () => {
    const { codes } = make();
    scan('a');
    scan('1');
    await flush();
    expect(codes).toEqual([]);
  });

  it('extracts the code from a QR payload carrying a full URL', async () => {
    const { codes } = make();
    scan('https://app.kuyumsmart.com.tr/p/ab12c');
    await flush();
    expect(codes).toEqual(['ab12c']);
  });

  it('ignores keystrokes aimed at a text field', async () => {
    const { codes } = make();
    const input = document.createElement('input');
    document.body.appendChild(input);

    scan('YZK-00003', input);
    input.remove();
    await flush();

    expect(codes).toEqual([]);
  });

  it('suppresses the same code repeated inside the cooldown, but not a different one', async () => {
    const { codes } = make();
    scan('YZK-00003');
    scan('YZK-00003');
    scan('ALY-00002');
    await flush();
    expect(codes).toEqual(['YZK-00003', 'ALY-00002']);
  });

  it('does not lose a code scanned while the previous one is still being handled', async () => {
    let release!: () => void;
    const firstHandlerDone = new Promise<void>((resolve) => (release = resolve));
    let calls = 0;
    const { codes } = make({ handle: () => (++calls === 1 ? firstHandlerDone : undefined) });

    scan('YZK-00003');
    scan('ALY-00002'); // swept a moment later, while the first lookup is still in flight
    await flush();
    expect(codes).toEqual(['YZK-00003']);

    release();
    await flush();

    expect(codes).toEqual(['YZK-00003', 'ALY-00002']);
  });

  it('keeps the queue moving when a handler rejects', async () => {
    const { codes } = make({
      handle: (code) => (code === 'YZK-00003' ? Promise.reject() : undefined),
    });

    scan('YZK-00003');
    scan('ALY-00002');
    await flush();

    expect(codes).toEqual(['YZK-00003', 'ALY-00002']);
  });

  it('gives the reader to the surface registered last', async () => {
    const list = make();
    const dialog = make(); // opened on top of the list

    scan('YZK-00003');
    await flush();

    expect(dialog.codes).toEqual(['YZK-00003']);
    expect(list.codes).toEqual([]);
  });

  it('falls back to the surface underneath once the one on top is disabled', async () => {
    const list = make();
    const dialogOpen = signal(true);
    const dialog = make({ enabled: dialogOpen });

    scan('YZK-00003');
    await flush();
    expect(dialog.codes).toEqual(['YZK-00003']);

    dialogOpen.set(false); // dialog closed — nothing on the list had to know
    scan('ALY-00002');
    await flush();
    expect(list.codes).toEqual(['ALY-00002']);
  });

  it('tells the handler where each code came from, so the two lookups stay apart', async () => {
    const { scanner, codes, sources } = make();

    scan('YZK-00003');
    scanner.submit('ALY-00002');
    await flush();

    expect(codes).toEqual(['YZK-00003', 'ALY-00002']);
    expect(sources).toEqual(['reader', 'typed']);
  });

  it('accepts a short typed code through submit(), which the reader gate would reject', async () => {
    const { scanner, codes } = make();
    // Three characters: under the reader's floor of 4, on the product code's floor of 3.
    expect(scanner.submit('ab1')).toBe(true);
    await flush();
    expect(codes).toEqual(['ab1']);
  });

  it('refuses a typed code below the product code floor, and says so', async () => {
    const { scanner, codes } = make();

    expect(scanner.submit('ab')).toBe(false);
    expect(scanner.submit('')).toBe(false);
    await flush();

    // Nothing reached the handler — the caller toasts on the `false`, the scanner stays silent.
    expect(codes).toEqual([]);
  });

  it('does not apply the repeat cooldown to submit(), because typing it twice means it twice', async () => {
    const { scanner, codes } = make();
    scanner.submit('YZK-00003');
    scanner.submit('YZK-00003');
    await flush();
    expect(codes).toEqual(['YZK-00003', 'YZK-00003']);
  });
});
