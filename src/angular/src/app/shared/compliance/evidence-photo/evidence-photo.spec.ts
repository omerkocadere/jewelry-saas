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
    which: 'camera' | 'upload' = 'camera',
  ) {
    const inputs = fixture.nativeElement.querySelectorAll('input[type=file]') as HTMLInputElement[];
    const input = inputs[which === 'camera' ? 0 : 1];
    Object.defineProperty(input, 'files', { value: [file], configurable: true });
    input.dispatchEvent(new Event('change'));
    // The read is a few async hops (a bitmap, a canvas, a FileReader) and its end is not an event the test can
    // await, so wait for its outcome — a value taken, or the refusal on screen — never for a guessed few ms: a
    // fixed sleep passed alone and failed once the whole suite ran in parallel.
    await vi.waitFor(() => {
      fixture.detectChanges();
      const settled =
        fixture.componentInstance.value() !== null ||
        fixture.nativeElement.querySelector('.text-accent-error') !== null;
      if (!settled) throw new Error('the file read has not finished');
    });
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

  it('offers the camera and a file picker, and only the camera is told to capture', async () => {
    const fixture = TestBed.createComponent(EvidencePhoto);
    fixture.detectChanges();

    const [camera, upload] = [
      ...fixture.nativeElement.querySelectorAll('input[type=file]'),
    ] as HTMLInputElement[];

    // The camera input opens the camera on a phone and cannot pick a file; the other is what lets a gallery photo or a
    // scanned PDF in, so it must not carry `capture`.
    expect(camera.getAttribute('capture')).toBe('environment');
    expect(camera.getAttribute('accept')).toBe('image/*');
    expect(upload.hasAttribute('capture')).toBe(false);
    expect(upload.getAttribute('accept')).toContain('image/*');
    expect(upload.getAttribute('accept')).toContain('application/pdf');

    const buttons = [...fixture.nativeElement.querySelectorAll('button')] as HTMLButtonElement[];
    expect(buttons.map((b) => b.textContent?.trim())).toEqual([
      'identification.evidence.take',
      'identification.evidence.upload',
    ]);
  });

  it('takes a photo chosen from a file the way it takes one from the camera: scaled down to a JPEG', async () => {
    vi.stubGlobal(
      'createImageBitmap',
      vi.fn(async () => ({ width: 3000, height: 4000, close: vi.fn() })),
    );
    vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockImplementation(
      () => ({ drawImage: vi.fn() }) as unknown as CanvasRenderingContext2D,
    );
    vi.spyOn(HTMLCanvasElement.prototype, 'toBlob').mockImplementation((callback, type) =>
      callback(new Blob(['gallery-bytes'], { type: type ?? 'image/jpeg' })),
    );

    const fixture = TestBed.createComponent(EvidencePhoto);
    fixture.detectChanges();
    await pick(fixture, fileOf('image/png'), 'upload');

    const taken = fixture.componentInstance.value();
    expect(taken?.contentType).toBe('image/jpeg');
    expect(taken?.data).toBe(btoa('gallery-bytes'));
  });

  it('takes a PDF from the file picker as it is', async () => {
    const fixture = TestBed.createComponent(EvidencePhoto);
    fixture.detectChanges();

    await pick(fixture, fileOf('application/pdf'), 'upload');

    const taken = fixture.componentInstance.value();
    expect(taken?.contentType).toBe('application/pdf');
  });

  it('wears the labels it is given, and its retake wording once something is taken', async () => {
    const fixture = TestBed.createComponent(EvidencePhoto);
    fixture.componentRef.setInput('takeLabel', 'identification.documentFront.take');
    fixture.componentRef.setInput('retakeLabel', 'identification.documentFront.retake');
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('identification.documentFront.take');

    await pick(fixture, fileOf('application/pdf'), 'upload');

    expect(fixture.nativeElement.textContent).toContain('identification.documentFront.retake');
    expect(fixture.nativeElement.textContent).not.toContain('identification.documentFront.take');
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
