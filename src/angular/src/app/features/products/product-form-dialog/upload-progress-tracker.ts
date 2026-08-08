import { HttpEvent, HttpEventType } from '@angular/common/http';
import { computed, DestroyRef, inject, signal, Service } from '@angular/core';

/** Lifecycle phase of a tracked upload. Components map this to localized text. */
export type UploadPhase = 'idle' | 'uploading' | 'processing';

interface UploadState {
  progress: number;
  uploadedBytes: number;
  startTime: number | null;
  phase: UploadPhase;
}

const IDLE_STATE: UploadState = { progress: 0, uploadedBytes: 0, startTime: null, phase: 'idle' };

// Real byte progress is shown up to this cap; the 90→99 remainder is the server-processing crawl.
const UPLOAD_PROGRESS_CAP = 90;
const PROCESSING_PROGRESS_CAP = 99;
const PROCESSING_TICK_MS = 1000;

/**
 * Tracks an in-flight multipart upload as reactive state: real byte progress up to 90%, then a
 * simulated 90→99 crawl while the server processes the response, snapping to 100 on completion.
 * Domain-agnostic and component-scoped — provide it in the component so each upload owns its state.
 */
@Service({ autoProvided: false })
export class UploadProgressTracker {
  private readonly state = signal<UploadState>(IDLE_STATE);
  private processingTimer: ReturnType<typeof setInterval> | null = null;

  readonly active = computed(() => this.state().phase !== 'idle');
  readonly processing = computed(() => this.state().phase === 'processing');
  readonly progress = computed(() => this.state().progress);
  readonly phase = computed(() => this.state().phase);

  /** Human-friendly upload throughput (e.g. "2.4 MB/s"); empty until data has flowed. */
  readonly speed = computed(() => {
    const { startTime, uploadedBytes } = this.state();
    const elapsedSeconds = startTime ? (Date.now() - startTime) / 1000 : 0;
    if (elapsedSeconds <= 0) return '';
    const mbPerSecond = uploadedBytes / elapsedSeconds / 1024 / 1024;
    return mbPerSecond > 1
      ? `${mbPerSecond.toFixed(1)} MB/s`
      : `${(mbPerSecond * 1024).toFixed(0)} KB/s`;
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => this.stopProcessingCrawl());
  }

  /** Begin tracking. Call right before subscribing, only when the request actually carries files. */
  begin(): void {
    this.stopProcessingCrawl();
    this.state.set({ ...IDLE_STATE, phase: 'uploading', startTime: Date.now() });
  }

  /** Feed each HttpEvent from the upload request; no-ops while idle (i.e. begin() was not called). */
  handle(event: HttpEvent<unknown>): void {
    if (this.state().phase === 'idle') return;

    if (event.type === HttpEventType.UploadProgress) {
      const total = event.total || event.loaded;
      const progress = Math.round((event.loaded / total) * UPLOAD_PROGRESS_CAP);
      this.state.update((s) => ({ ...s, uploadedBytes: event.loaded, progress }));
      if (event.loaded >= total) this.startProcessingCrawl();
    } else if (event.type === HttpEventType.Response) {
      this.stopProcessingCrawl();
      this.state.set({ ...IDLE_STATE, progress: 100 });
    }
  }

  /** Clear all state (on error or when the host form resets). */
  reset(): void {
    this.stopProcessingCrawl();
    this.state.set(IDLE_STATE);
  }

  // Slowly advances 90→99 while the server processes, so the bar never looks frozen.
  private startProcessingCrawl(): void {
    if (this.processingTimer) return;
    this.state.update((s) => ({ ...s, phase: 'processing' }));
    this.processingTimer = setInterval(() => {
      this.state.update((s) => ({
        ...s,
        progress: Math.min(PROCESSING_PROGRESS_CAP, s.progress + 1),
      }));
    }, PROCESSING_TICK_MS);
  }

  private stopProcessingCrawl(): void {
    if (this.processingTimer) {
      clearInterval(this.processingTimer);
      this.processingTimer = null;
    }
  }
}
