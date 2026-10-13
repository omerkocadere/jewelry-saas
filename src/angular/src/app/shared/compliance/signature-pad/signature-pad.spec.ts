import { TestBed } from '@angular/core/testing';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { providePrimeNG } from 'primeng/config';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { SignaturePad } from './signature-pad';

const DRAWN = 'data:image/png;base64,AAA';
const SIGNATURE = { data: 'AAA', contentType: 'image/png' };

describe('SignaturePad', () => {
  let strokes: string[];

  beforeEach(() => {
    strokes = [];
    // jsdom has no 2D canvas: a context that remembers the strokes, and a drawing that reads as a PNG.
    vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockImplementation(
      () =>
        ({
          scale: vi.fn(),
          beginPath: () => strokes.push('begin'),
          moveTo: () => strokes.push('move'),
          lineTo: () => strokes.push('line'),
          stroke: () => strokes.push('stroke'),
          fillRect: () => strokes.push('paper'),
        }) as unknown as CanvasRenderingContext2D,
    );
    vi.spyOn(HTMLCanvasElement.prototype, 'toDataURL').mockReturnValue(DRAWN);

    TestBed.configureTestingModule({
      imports: [SignaturePad],
      providers: [provideTranslocoTesting(), providePrimeNG()],
    });
  });

  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  function render() {
    const fixture = TestBed.createComponent(SignaturePad);
    fixture.detectChanges();
    const canvas = fixture.nativeElement.querySelector('canvas') as HTMLCanvasElement;
    const pointer = (type: string) => canvas.dispatchEvent(new MouseEvent(type, { bubbles: true }));
    return { fixture, canvas, pointer };
  }

  /** The box's size as the layout reports it — jsdom has none. */
  const sized = (canvas: HTMLCanvasElement, width: number, height: number) => {
    Object.defineProperty(canvas, 'clientWidth', { value: width, configurable: true });
    Object.defineProperty(canvas, 'clientHeight', { value: height, configurable: true });
  };

  /** A ResizeObserver whose callbacks the test fires itself. */
  const watchedResizes = () => {
    const fire: (() => void)[] = [];
    vi.stubGlobal(
      'ResizeObserver',
      class {
        readonly observe = vi.fn();
        readonly disconnect = vi.fn();
        constructor(callback: () => void) {
          fire.push(callback);
        }
      },
    );
    return () => fire.forEach((callback) => callback());
  };

  it('keeps the drawing when the box changes size — redrawn into the new one and handed back again', () => {
    // A phone turned on its side: the canvas is re-backed with new pixels, which empties it. The strokes are kept as
    // fractions of the box, so the signature is drawn again instead of left where the finger no longer is.
    const resized = watchedResizes();
    const { fixture, canvas, pointer } = render();
    sized(canvas, 300, 160);
    resized();
    pointer('pointerdown');
    pointer('pointermove');
    pointer('pointerup');
    const linesBefore = strokes.filter((s) => s === 'line').length;
    const handedBackBefore = vi.mocked(HTMLCanvasElement.prototype.toDataURL).mock.calls.length;

    sized(canvas, 200, 160);
    resized();

    expect(strokes.filter((s) => s === 'line').length).toBeGreaterThan(linesBefore);
    expect(vi.mocked(HTMLCanvasElement.prototype.toDataURL).mock.calls.length).toBeGreaterThan(
      handedBackBefore,
    );
    expect(fixture.componentInstance.value()).toEqual(SIGNATURE);
  });

  it('leaves the drawing alone when the box did not change size', () => {
    const resized = watchedResizes();
    const { canvas, pointer } = render();
    sized(canvas, 300, 160);
    resized();
    pointer('pointerdown');
    pointer('pointermove');
    pointer('pointerup');
    const strokesBefore = strokes.length;

    resized();

    expect(strokes).toHaveLength(strokesBefore);
  });

  it('hands back the drawing as a PNG, without the data URL prefix, when a stroke ends', () => {
    const { fixture, pointer } = render();

    pointer('pointerdown');
    pointer('pointermove');
    pointer('pointerup');

    expect(fixture.componentInstance.value()).toEqual(SIGNATURE);
    expect(strokes).toContain('line');
  });

  it('paints the pad white before any ink, so the PNG is not ink on transparent pixels', () => {
    const { pointer } = render();
    pointer('pointerdown');
    pointer('pointermove');
    pointer('pointerup');

    expect(strokes.indexOf('paper')).toBeGreaterThanOrEqual(0);
    expect(strokes.indexOf('paper')).toBeLessThan(strokes.indexOf('line'));
  });

  it('says nothing for a tap that drew nothing', () => {
    const { fixture, pointer } = render();

    pointer('pointerdown');
    pointer('pointerup');

    expect(fixture.componentInstance.value()).toBeNull();
  });

  it('clears back to null', () => {
    const { fixture, pointer } = render();
    pointer('pointerdown');
    pointer('pointermove');
    pointer('pointerup');

    (fixture.nativeElement.querySelector('button') as HTMLButtonElement).click();

    expect(fixture.componentInstance.value()).toBeNull();
    expect(strokes.at(-1)).toBe('paper');
  });
});
