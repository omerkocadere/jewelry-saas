import { TestBed } from '@angular/core/testing';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { providePrimeNG } from 'primeng/config';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { EvidencePhoto } from './evidence-photo';

/** A file the picker could hand over. */
const fileOf = (type: string, size = 100) =>
  new File([new Uint8Array(size)], type === 'application/pdf' ? 'form.pdf' : 'form.jpg', { type });

describe('EvidencePhoto', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [EvidencePhoto],
      providers: [provideTranslocoTesting(), providePrimeNG()],
    });
  });

  afterEach(() => vi.restoreAllMocks());

  /** Picks a file the way the browser does: the input's `files` set, then `change`. */
  async function pick(
    fixture: ReturnType<typeof TestBed.createComponent<EvidencePhoto>>,
    file: File,
  ) {
    const input = fixture.nativeElement.querySelector('input[type=file]') as HTMLInputElement;
    Object.defineProperty(input, 'files', { value: [file], configurable: true });
    input.dispatchEvent(new Event('change'));
    // The read is a few async hops: a bitmap, a canvas, a FileReader.
    await vi.waitFor(() => fixture.detectChanges());
    await new Promise((resolve) => setTimeout(resolve, 30));
    fixture.detectChanges();
  }

  it('scales a photo down to a JPEG and hands it back without the data-URL prefix', async () => {
    const close = vi.fn();
    vi.stubGlobal(
      'createImageBitmap',
      vi.fn(async () => ({ width: 4000, height: 3000, close })),
    );
    const drawn: number[] = [];
    vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockImplementation(
      () =>
        ({
          drawImage: (_bitmap: unknown, _x: number, _y: number, w: number, h: number) =>
            drawn.push(w, h),
        }) as unknown as CanvasRenderingContext2D,
    );
    vi.spyOn(HTMLCanvasElement.prototype, 'toBlob').mockImplementation((callback, type) =>
      callback(new Blob(['jpeg-bytes'], { type: type ?? 'image/jpeg' })),
    );

    const fixture = TestBed.createComponent(EvidencePhoto);
    fixture.detectChanges();
    await pick(fixture, fileOf('image/jpeg'));

    const value = fixture.componentInstance.value();
    expect(value?.contentType).toBe('image/jpeg');
    expect(value?.data).toBe(btoa('jpeg-bytes'));
    // The long side comes down to 2000 px, the proportions kept.
    expect(drawn).toEqual([2000, 1500]);
    // A 12 MP bitmap is held until it is closed, not until the next collection.
    expect(close).toHaveBeenCalledOnce();
  });

  it('passes a PDF as it is', async () => {
    const fixture = TestBed.createComponent(EvidencePhoto);
    fixture.detectChanges();

    await pick(fixture, fileOf('application/pdf'));

    const taken = fixture.componentInstance.value();
    expect(taken?.contentType).toBe('application/pdf');
    expect(fixture.nativeElement.textContent).toContain('identification.evidence.pdf');
  });

  it('refuses a PDF over 5 MB, says so, and keeps nothing', async () => {
    const fixture = TestBed.createComponent(EvidencePhoto);
    fixture.detectChanges();

    await pick(fixture, fileOf('application/pdf', 5_000_001));

    expect(fixture.componentInstance.value()).toBeNull();
    expect(fixture.nativeElement.textContent).toContain('identification.evidence.unreadable');
  });
});
