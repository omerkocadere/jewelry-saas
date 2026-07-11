import { HttpEventType, HttpProgressEvent, HttpResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { UploadProgressTracker } from './upload-progress-tracker';

function uploadProgress(loaded: number, total: number): HttpProgressEvent {
  return { type: HttpEventType.UploadProgress, loaded, total };
}

describe('UploadProgressTracker', () => {
  let tracker: UploadProgressTracker;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [UploadProgressTracker] });
    tracker = TestBed.inject(UploadProgressTracker);
    vi.useFakeTimers();
  });

  afterEach(() => vi.useRealTimers());

  it('starts idle', () => {
    expect(tracker.active()).toBe(false);
    expect(tracker.processing()).toBe(false);
    expect(tracker.progress()).toBe(0);
    expect(tracker.phase()).toBe('idle');
  });

  it('ignores events until begin() is called', () => {
    tracker.handle(uploadProgress(500, 1000));
    expect(tracker.active()).toBe(false);
    expect(tracker.progress()).toBe(0);
  });

  it('activates on begin()', () => {
    tracker.begin();
    expect(tracker.active()).toBe(true);
    expect(tracker.phase()).toBe('uploading');
    expect(tracker.progress()).toBe(0);
  });

  it('maps real byte progress onto the 0–90% band', () => {
    tracker.begin();
    tracker.handle(uploadProgress(500, 1000)); // 50% → 45
    expect(tracker.progress()).toBe(45);
    tracker.handle(uploadProgress(1000, 1000)); // 100% → 90
    expect(tracker.progress()).toBe(90);
  });

  it('enters processing and crawls 90→99 once bytes are fully sent', () => {
    tracker.begin();
    tracker.handle(uploadProgress(1000, 1000));
    expect(tracker.processing()).toBe(true);
    expect(tracker.progress()).toBe(90);

    vi.advanceTimersByTime(3000);
    expect(tracker.progress()).toBe(93);

    vi.advanceTimersByTime(60_000); // far past the ceiling
    expect(tracker.progress()).toBe(99);
  });

  it('snaps to 100 and goes idle on the response, stopping the crawl', () => {
    tracker.begin();
    tracker.handle(uploadProgress(1000, 1000));
    tracker.handle(new HttpResponse({ status: 200 }));

    expect(tracker.progress()).toBe(100);
    expect(tracker.active()).toBe(false);
    expect(tracker.processing()).toBe(false);

    vi.advanceTimersByTime(5000); // crawl must be stopped — progress stays put
    expect(tracker.progress()).toBe(100);
  });

  it('reset() clears state and stops the crawl', () => {
    tracker.begin();
    tracker.handle(uploadProgress(1000, 1000));
    tracker.reset();

    expect(tracker.active()).toBe(false);
    expect(tracker.progress()).toBe(0);
    expect(tracker.phase()).toBe('idle');

    vi.advanceTimersByTime(5000);
    expect(tracker.progress()).toBe(0);
  });

  it('reports throughput once bytes and time have elapsed', () => {
    tracker.begin(); // startTime = now
    vi.advanceTimersByTime(2000); // 2 seconds pass
    tracker.handle(uploadProgress(4 * 1024 * 1024, 8 * 1024 * 1024)); // 4 MB in 2 s = 2 MB/s
    expect(tracker.speed()).toBe('2.0 MB/s');
  });
});
