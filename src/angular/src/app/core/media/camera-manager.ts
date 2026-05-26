import { computed, Injectable, signal } from '@angular/core';

/**
 * Low-level camera service. Manages MediaStream lifecycle.
 *
 * Responsibilities: open camera, stop camera, capture a frame as base64.
 * Does NOT know about barcode detection or any higher-level feature.
 *
 * Usage:
 *   Inject directly for photo capture (product images, etc.)
 *   Inject via CameraScannerService for barcode scanning.
 */
@Injectable({ providedIn: 'root' })
export class CameraManager {
  readonly #stream = signal<MediaStream | null>(null);
  readonly #error = signal<string | null>(null);
  /** Incremented on every stop() to invalidate any in-flight start() calls. */
  #sessionId = 0;

  readonly stream = this.#stream.asReadonly();
  readonly error = this.#error.asReadonly();
  readonly isActive = computed(() => this.#stream() !== null);

  /** Opens the rear-facing camera. Returns true on success. */
  async start(): Promise<boolean> {
    this.stop();
    this.#error.set(null);
    const sessionId = this.#sessionId;

    if (!navigator.mediaDevices?.getUserMedia) {
      this.#error.set('kiosk.camera.noSupport');
      return false;
    }

    try {
      const stream = await navigator.mediaDevices.getUserMedia({
        video: {
          facingMode: 'environment',
          width: { ideal: 1280 },
          height: { ideal: 720 },
        },
      });

      // stop() was called while getUserMedia was pending (e.g. component destroyed
      // during the permission prompt). Discard the stream to prevent a resource leak.
      if (this.#sessionId !== sessionId) {
        for (const track of stream.getTracks()) track.stop();
        return false;
      }

      this.#stream.set(stream);
      return true;
    } catch (err) {
      if (this.#sessionId !== sessionId) return false; // stale — discard silently
      this.#error.set(this.mapError(err));
      return false;
    }
  }

  /** Stops the camera and releases all media tracks. */
  stop(): void {
    ++this.#sessionId; // invalidate any pending start() call
    const stream = this.#stream();
    if (stream) {
      for (const track of stream.getTracks()) track.stop();
    }
    this.#stream.set(null);
    // Note: #error is intentionally NOT cleared here so that errors from the
    // last session remain visible in the template until the next start() attempt.
  }

  /**
   * Captures the current video frame as a base64-encoded JPEG.
   * Throws if the camera is not active or the video has not yet decoded any frame.
   */
  capture(video: HTMLVideoElement): string {
    if (!this.isActive()) throw new Error('Camera is not active.');
    if (!video.videoWidth || !video.videoHeight) throw new Error('Video is not ready.');

    const canvas = document.createElement('canvas');
    canvas.width = video.videoWidth;
    canvas.height = video.videoHeight;

    const ctx = canvas.getContext('2d');
    if (!ctx) throw new Error('Could not create canvas context.');

    ctx.drawImage(video, 0, 0);
    // Full quality — callers can compress via image.utils.ts if needed
    const result = canvas.toDataURL('image/jpeg', 1);
    // Release the pixel buffer immediately (GC is not guaranteed to do it promptly).
    canvas.width = 0;
    canvas.height = 0;
    return result;
  }

  private mapError(err: unknown): string {
    if (err instanceof Error) {
      if (err.name === 'NotAllowedError') return 'kiosk.camera.permissionDenied';
      if (err.name === 'NotFoundError') return 'kiosk.camera.notFound';
      if (err.name === 'NotReadableError') return 'kiosk.camera.inUse';
      if (err.name === 'SecurityError') return 'kiosk.camera.noSupport';
      if (err.name === 'AbortError') return 'kiosk.camera.error';
    }
    return 'kiosk.camera.error';
  }
}
