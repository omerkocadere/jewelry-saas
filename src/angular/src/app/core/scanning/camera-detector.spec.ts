import { TestBed } from '@angular/core/testing';
import { CameraManager } from '@core/media';
import type { DetectedBarcode } from 'barcode-detector/ponyfill';
import { CameraDetector } from './camera-detector';

const { detectMock } = vi.hoisted(() => ({ detectMock: vi.fn() }));

// The real BarcodeDetector lazily fetches a ZXing WASM binary from a CDN — never let a test
// anywhere near that. Replacing the whole module keeps the detection loop under test without
// touching the real (polyfilled) decoder at all.
//
// This must stay the *only* `vi.mock('barcode-detector/ponyfill')` in the suite. Angular's
// unit-test builder runs Vitest with `isolate: false`, so spec files share one module registry and
// the first factory to run wins for the whole worker — a second stub elsewhere would silently
// replace this one, and `detect()` would return whatever that file happened to define.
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

describe('CameraDetector.detect$()', () => {
  let detector: CameraDetector;

  beforeEach(() => {
    detectMock.mockReset();
    TestBed.configureTestingModule({ providers: [CameraDetector, CameraManager] });
    detector = TestBed.inject(CameraDetector);
    vi.useFakeTimers();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('emits a decoded barcode value', async () => {
    detectMock.mockResolvedValue([barcode('ABC123')]);
    const values: string[] = [];
    const sub = detector.detect$(fakeVideo()).subscribe((v) => values.push(v));

    await vi.advanceTimersByTimeAsync(200);

    expect(values).toEqual(['ABC123']);
    sub.unsubscribe();
  });

  it('keeps emitting a value still in frame, leaving repeat suppression to Scanner', async () => {
    detectMock.mockResolvedValue([barcode('ABC123')]);
    const values: string[] = [];
    const sub = detector.detect$(fakeVideo()).subscribe((v) => values.push(v));

    await vi.advanceTimersByTimeAsync(600); // three ticks

    expect(values).toEqual(['ABC123', 'ABC123', 'ABC123']);
    sub.unsubscribe();
  });

  it('skips ticks while the video has not buffered enough data', async () => {
    detectMock.mockResolvedValue([barcode('ABC123')]);
    const notReady = fakeVideo(HTMLMediaElement.HAVE_CURRENT_DATA);
    const sub = detector.detect$(notReady).subscribe();

    await vi.advanceTimersByTimeAsync(1000);

    expect(detectMock).not.toHaveBeenCalled();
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
    const sub = detector.detect$(fakeVideo()).subscribe();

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
    const sub = detector.detect$(fakeVideo()).subscribe({ error: () => (errored = true) });

    await vi.advanceTimersByTimeAsync(200 * 5); // below the 10-failure threshold

    expect(errored).toBe(false);
    expect(detector.error()).toBeNull();
    sub.unsubscribe();
  });

  it('errors the stream and sets a detection error after 10 consecutive failures', async () => {
    detectMock.mockRejectedValue(new Error('detector down'));
    let errored = false;
    const sub = detector.detect$(fakeVideo()).subscribe({ error: () => (errored = true) });

    await vi.advanceTimersByTimeAsync(200 * 10);

    expect(errored).toBe(true);
    expect(detector.error()).toBe('camera.error');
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
    const sub = detector.detect$(fakeVideo()).subscribe({ error: () => (errored = true) });

    await vi.advanceTimersByTimeAsync(200 * 19);

    expect(errored).toBe(false);
    sub.unsubscribe();
  });

  it('stops calling detect() once unsubscribed', async () => {
    detectMock.mockResolvedValue([]);
    const sub = detector.detect$(fakeVideo()).subscribe();

    await vi.advanceTimersByTimeAsync(200);
    const callsBeforeUnsubscribe = detectMock.mock.calls.length;
    sub.unsubscribe();

    await vi.advanceTimersByTimeAsync(2000);

    expect(detectMock.mock.calls.length).toBe(callsBeforeUnsubscribe);
  });
});
