import { Injectable, signal } from '@angular/core';

@Injectable({
  providedIn: 'root',
})
export class CameraService {
  // ============ STATE ============
  // Private streams
  private stream: MediaStream | null = null;

  // Private Signals (#)
  readonly #isActive = signal(false);
  readonly #error = signal<string | null>(null);

  // Public Readonly Signals
  readonly isActive = this.#isActive.asReadonly();
  readonly error = this.#error.asReadonly();

  // ============ ACTIONS ============

  /**
   * Starts the camera and returns the stream.
   * Used with <video [srcObject]="stream">.
   */
  async start(): Promise<MediaStream | null> {
    this.#error.set(null);

    if (!navigator.mediaDevices?.getUserMedia) {
      this.#error.set('No camera support on this device.');
      return null;
    }

    try {
      this.stream = await navigator.mediaDevices.getUserMedia({
        video: {
          facingMode: 'environment', // Prefer rear camera
          width: { ideal: 1280 },
          height: { ideal: 720 },
        },
      });

      this.#isActive.set(true);
      return this.stream;
    } catch (err: unknown) {
      this.handleError(err);
      return null;
    }
  }

  stop(): void {
    if (this.stream) {
      for (const track of this.stream.getTracks()) {
        track.stop();
      }
      this.stream = null;
    }
    this.#isActive.set(false);
    this.#error.set(null);
  }

  /**
   * Captures the current frame from the video element.
   * @returns Base64 string
   */
  capture(videoElement: HTMLVideoElement): string {
    if (!this.stream || !this.#isActive()) {
      throw new Error('Camera is not active.');
    }

    const canvas = document.createElement('canvas');
    canvas.width = videoElement.videoWidth;
    canvas.height = videoElement.videoHeight;

    const ctx = canvas.getContext('2d');
    if (!ctx) throw new Error('Could not create canvas context.');

    // Draw the image
    ctx.drawImage(videoElement, 0, 0);

    // Get at highest quality (compression will be handled by image.utils.ts)
    return canvas.toDataURL('image/jpeg', 1);
  }

  // ============ INTERNAL ============

  private handleError(error: unknown): void {
    let msg = 'Camera error occurred.';
    if (error instanceof Error) {
      if (error.name === 'NotAllowedError') msg = 'Camera permission denied.';
      else if (error.name === 'NotFoundError') msg = 'Camera not found.';
    }

    console.error('Camera Error:', error);
    this.#error.set(msg);
  }
}
