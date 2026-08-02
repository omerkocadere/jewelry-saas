import { TestBed } from '@angular/core/testing';
import type { DetectedBarcode } from 'barcode-detector/ponyfill';
import { CameraManager } from './camera-manager';
import { CameraScanner } from './camera-scanner';

const { detectMock } = vi.hoisted(() => ({ detectMock: vi.fn() }));

// The real BarcodeDetector lazily fetches a ZXing WASM binary from a CDN — never let a test
// anywhere near that. Replacing the whole module keeps scan()'s detection loop under test
// without touching the real (polyfilled) barcode decoder at all.
vi.mock('barcode-detector/ponyfill', () => ({
  BarcodeDetector: class {
    detect = detectMock;
  },
}));

function barcode(rawValue: string): DetectedBarcode {
  return { rawValue } as DetectedBarcode;
}

function fakeVideo(readyState: number = HTMLMediaElement.HAVE_ENOUGH_DATA): HTMLVideoElement {
  return { readyState } as HTMLVideoElement;
}

describe('CameraScanner.scan()', () => {
  let scanner: CameraScanner;

  beforeEach(() => {
    detectMock.mockReset();
    TestBed.configureTestingModule({ providers: [CameraScanner, CameraManager] });
    scanner = TestBed.inject(CameraScanner);
    vi.useFakeTimers();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('emits a decoded barcode value', async () => {
    detectMock.mockResolvedValue([barcode('ABC123')]);
    const values: string[] = [];
    const sub = scanner.scan(fakeVideo()).subscribe((v) => values.push(v));

    await vi.advanceTimersByTimeAsync(200);

    expect(values).toEqual(['ABC123']);
    sub.unsubscribe();
  });

  it('skips ticks while the video has not buffered enough data', async () => {
    detectMock.mockResolvedValue([barcode('ABC123')]);
    const notReady = fakeVideo(HTMLMediaElement.HAVE_CURRENT_DATA);
    const sub = scanner.scan(notReady).subscribe();

    await vi.advanceTimersByTimeAsync(1000);

    expect(detectMock).not.toHaveBeenCalled();
    sub.unsubscribe();
  });

  it('suppresses duplicate emissions of the same value within the 2s cooldown', async () => {
    detectMock.mockResolvedValue([barcode('ABC123')]);
    const values: string[] = [];
    const sub = scanner.scan(fakeVideo()).subscribe((v) => values.push(v));

    await vi.advanceTimersByTimeAsync(200); // tick 1 — emits
    await vi.advanceTimersByTimeAsync(200); // tick 2 — still within cooldown
    await vi.advanceTimersByTimeAsync(200); // tick 3 — still within cooldown
    expect(values).toEqual(['ABC123']);

    await vi.advanceTimersByTimeAsync(2000); // past the cooldown window
    expect(values).toEqual(['ABC123', 'ABC123']);

    sub.unsubscribe();
  });

  it('drops overlapping ticks while a detect() call is still in flight', async () => {
    let resolveDetect!: (value: DetectedBarcode[]) => void;
    detectMock.mockImplementation(
      () =>
        new Promise<DetectedBarcode[]>((resolve) => {
          resolveDetect = resolve;
        }),
    );
    const sub = scanner.scan(fakeVideo()).subscribe();

    await vi.advanceTimersByTimeAsync(200); // tick 1 starts a detect() call that never resolves
    await vi.advanceTimersByTimeAsync(600); // several more ticks pass while it's still pending
    expect(detectMock).toHaveBeenCalledTimes(1);

    resolveDetect([]);
    await vi.advanceTimersByTimeAsync(200); // now free to start a new detect() call
    expect(detectMock).toHaveBeenCalledTimes(2);

    sub.unsubscribe();
  });

  it('tolerates transient detection failures without erroring the stream', async () => {
    detectMock.mockRejectedValue(new Error('transient'));
    let errored = false;
    const sub = scanner.scan(fakeVideo()).subscribe({ error: () => (errored = true) });

    await vi.advanceTimersByTimeAsync(200 * 5); // below the 10-failure threshold

    expect(errored).toBe(false);
    expect(scanner.error()).toBeNull();
    sub.unsubscribe();
  });

  it('errors the stream and sets a detection error after 10 consecutive failures', async () => {
    detectMock.mockRejectedValue(new Error('detector down'));
    let errored = false;
    const sub = scanner.scan(fakeVideo()).subscribe({ error: () => (errored = true) });

    await vi.advanceTimersByTimeAsync(200 * 10);

    expect(errored).toBe(true);
    expect(scanner.error()).toBe('camera.error');
    sub.unsubscribe();
  });

  it('resets the consecutive-error count on a successful detect(), so an isolated success does not let failures accumulate toward the threshold', async () => {
    let call = 0;
    detectMock.mockImplementation(() => {
      call++;
      // 9 failures, 1 success, 9 more failures. Never 10 *in a row*, but 18 in total — so this
      // only stays under the threshold if the success actually resets the counter. A shorter run
      // would pass either way and prove nothing.
      if (call === 10) return Promise.resolve([]);
      return Promise.reject(new Error('transient'));
    });
    let errored = false;
    const sub = scanner.scan(fakeVideo()).subscribe({ error: () => (errored = true) });

    await vi.advanceTimersByTimeAsync(200 * 19);

    expect(errored).toBe(false);
    sub.unsubscribe();
  });

  it('stops calling detect() once unsubscribed', async () => {
    detectMock.mockResolvedValue([]);
    const sub = scanner.scan(fakeVideo()).subscribe();

    await vi.advanceTimersByTimeAsync(200);
    const callsBeforeUnsubscribe = detectMock.mock.calls.length;
    sub.unsubscribe();

    await vi.advanceTimersByTimeAsync(2000);

    expect(detectMock.mock.calls.length).toBe(callsBeforeUnsubscribe);
  });
});
