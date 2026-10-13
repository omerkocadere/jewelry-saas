import {
  afterNextRender,
  Component,
  DestroyRef,
  ElementRef,
  inject,
  model,
  viewChild,
} from '@angular/core';
import { injectT } from '@core/i18n';
import { ButtonDirective } from 'primeng/button';

/** A point of a stroke, as fractions (0 to 1) of the pad's width and height. */
interface Point {
  readonly x: number;
  readonly y: number;
}

/**
 * A signature drawn with a finger (Tedbirler Yön. md. 6/1 "imza örneği"). The value is the drawing as a PNG data URL, or
 * null while nothing is drawn.
 *
 * <p>Sized to its box. `touch-none` keeps the page from scrolling under the finger on a phone, and the canvas is white
 * whatever the theme: a signature is a document, and ink on a dark canvas is not what anyone signed.</p>
 *
 * <p><b>The strokes are kept as fractions of the box.</b> Backing the canvas with new pixels — a phone turned on its side,
 * a window resized — empties it. The signature is drawn again into the new box, and handed back again, instead of left
 * where the finger no longer is.</p>
 */
@Component({
  selector: 'app-signature-pad',
  imports: [ButtonDirective],
  template: `
    <div class="flex flex-col gap-2">
      <canvas
        #canvas
        class="rounded-border border-surface h-40 w-full touch-none border bg-white"
        [attr.aria-label]="t('identification.signature.pad')"
        (pointerdown)="start($event)"
        (pointermove)="draw($event)"
        (pointerup)="end()"
        (pointercancel)="end()"
      ></canvas>
      <button pButton type="button" severity="secondary" size="small" (click)="clear()">
        <i class="pi pi-eraser" aria-hidden="true"></i>
        {{ t('identification.signature.clear') }}
      </button>
    </div>
  `,
})
export class SignaturePad {
  protected readonly t = injectT();

  readonly value = model<string | null>(null);

  private readonly canvas = viewChild.required<ElementRef<HTMLCanvasElement>>('canvas');
  private readonly destroyRef = inject(DestroyRef);
  private drawing = false;
  private strokes: Point[][] = [];
  private fitted = { width: 0, height: 0 };

  constructor() {
    afterNextRender(() => {
      this.fit();
      if (typeof ResizeObserver === 'undefined') return;

      const observer = new ResizeObserver(() => this.refit());
      observer.observe(this.canvas().nativeElement);
      this.destroyRef.onDestroy(() => observer.disconnect());
    });
  }

  private get context(): CanvasRenderingContext2D | null {
    return this.canvas().nativeElement.getContext('2d');
  }

  /** Backs the canvas with device pixels, so the stroke is sharp on a phone. */
  private fit(): void {
    const canvas = this.canvas().nativeElement;
    const ratio = globalThis.devicePixelRatio || 1;
    this.fitted = { width: canvas.clientWidth, height: canvas.clientHeight };
    canvas.width = canvas.clientWidth * ratio;
    canvas.height = canvas.clientHeight * ratio;

    const context = this.context;
    if (!context) return;

    context.scale(ratio, ratio);
    context.lineWidth = 2;
    context.lineCap = 'round';
    context.lineJoin = 'round';
    context.strokeStyle = '#000';
  }

  /** The box changed size: new pixels, the same signature, drawn again and handed back. */
  private refit(): void {
    const { clientWidth, clientHeight } = this.canvas().nativeElement;
    if (clientWidth === this.fitted.width && clientHeight === this.fitted.height) return;

    this.fit();
    this.redraw();
    if (this.strokes.some((stroke) => stroke.length > 1)) {
      this.value.set(this.canvas().nativeElement.toDataURL('image/png'));
    }
  }

  private redraw(): void {
    const context = this.context;
    if (!context) return;

    const { width, height } = this.fitted;
    for (const stroke of this.strokes) {
      if (stroke.length < 2) continue;

      context.beginPath();
      context.moveTo(stroke[0].x * width, stroke[0].y * height);
      for (const point of stroke.slice(1)) context.lineTo(point.x * width, point.y * height);
      context.stroke();
    }
  }

  /** A point of the stroke as a fraction of the box — the same place whatever size the box is drawn at. */
  private pointOf(event: PointerEvent): Point {
    const { width, height } = this.fitted;
    return { x: width > 0 ? event.offsetX / width : 0, y: height > 0 ? event.offsetY / height : 0 };
  }

  protected start(event: PointerEvent): void {
    const context = this.context;
    if (!context) return;

    this.canvas().nativeElement.setPointerCapture?.(event.pointerId);
    this.drawing = true;
    this.strokes.push([this.pointOf(event)]);
    context.beginPath();
    context.moveTo(event.offsetX, event.offsetY);
  }

  protected draw(event: PointerEvent): void {
    const context = this.context;
    if (!this.drawing || !context) return;

    this.strokes.at(-1)?.push(this.pointOf(event));
    context.lineTo(event.offsetX, event.offsetY);
    context.stroke();
  }

  protected end(): void {
    if (!this.drawing) return;

    this.drawing = false;
    if (this.strokes.at(-1)?.length === 1) this.strokes.pop();
    else this.value.set(this.canvas().nativeElement.toDataURL('image/png'));
  }

  protected clear(): void {
    const canvas = this.canvas().nativeElement;
    this.context?.clearRect(0, 0, canvas.width, canvas.height);
    this.strokes = [];
    this.value.set(null);
  }
}
