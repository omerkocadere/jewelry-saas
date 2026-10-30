import {
  afterNextRender,
  computed,
  DestroyRef,
  Directive,
  ElementRef,
  inject,
  input,
  signal,
} from '@angular/core';
import { NavigationStore } from '@core/state/navigation.store';
import { Table } from 'primeng/table';

/**
 * How tall a table's own scroll box may be: what the screen has left below where the box starts,
 * once everything under it has taken its share. Never less than `floor`: a window too short for
 * that scrolls the page, instead of leaving a table that shows one row.
 *
 * Rounded down, so a fraction of a pixel can never push the page into a scrollbar of its own.
 */
export function fitHeight(viewport: number, top: number, after: number, floor: number): number {
  return Math.max(floor, Math.floor(viewport - top - after));
}

/**
 * Keeps a `p-table` on the screen: its scroll box takes the height the viewport has left, so the
 * horizontal scrollbar sits at the table's bottom edge — in reach — instead of at the end of a page of
 * rows, and the paginator and anything after it stay in view.
 *
 * <p>Measured, not calculated. `calc(100vh - 20rem)` is right only for the page it was tuned on: an
 * open filter panel, a wrapped row of chips, the subscription banner or the topbar's compact mode each
 * move the table, and the page scrolls by exactly that much (the filter panel alone: 271px). The
 * distance to the screen's bottom is not a constant but what is on the page, so it is read from the
 * page: where the scroll box starts, and what lies between its bottom edge and the end of {@link bounds}.</p>
 *
 * <p>The box measured is PrimeNG's own (`Table.wrapperViewChild`), not the `p-table` element: a table
 * with `[paginator]` draws its paginator inside the element, and that height belongs to what is under
 * the box, not to the box.</p>
 *
 * <p>Re-read whenever any ancestor of the table changes size — the filter panel unfolding, a row count
 * that changes the paginator, the batch bar appearing, the topbar toggled, a dialog taking the page
 * scrollbar — and when the window is resized. Reads are batched to a frame, and a value that has not
 * changed does not touch the table, so its own resizing does not feed back into itself.</p>
 *
 * <pre>
 * &lt;p-table [appViewportFit]="host" #fit="appViewportFit" [scrollable]="true" [scrollHeight]="fit.height()"&gt;
 * </pre>
 *
 * <p>The page is the scroller here (see `app-shell.html`), so the box's top is its place in the
 * document, which is the same wherever the page is scrolled to.</p>
 */
@Directive({
  selector: 'p-table[appViewportFit]',
  exportAs: 'appViewportFit',
  host: { '(window:resize)': 'schedule()' },
})
export class ViewportFit {
  /**
   * What the page draws after the table and whose end is the end of the content: the screen's own
   * component host, so the paginator, a batch bar under the card and the card's padding are all inside
   * it. A block element (`host: { class: 'block' }`) that contains the table.
   */
  readonly bounds = input.required<HTMLElement>({ alias: 'appViewportFit' });

  /**
   * The shortest the scroll box is made, in px — 14rem: the header and two rows of an order list, whose
   * rows are three lines tall. Lower than a table's usual "five rows" on purpose: the point is the
   * scrollbar within reach, and a 1366x768 laptop with the topbar on leaves this table about 300px.
   */
  readonly floor = input(224);

  private readonly measured = signal<string | undefined>(undefined);
  private readonly mobile = inject(NavigationStore).isMobile;

  /**
   * The `scrollHeight` for the table, in px; unset until the first read, which is before the first
   * paint, and unset on a phone. There the page is the one thing that scrolls up and down: a box of
   * its own would be a second vertical scroll under the thumb, a few rows tall at best
   * (`frontend.md`, Mobile-first).
   */
  readonly height = computed(() => (this.mobile() ? undefined : this.measured()));

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly table = inject(Table);
  private readonly destroyRef = inject(DestroyRef);
  private frame = 0;

  constructor() {
    afterNextRender(() => {
      const observer = new ResizeObserver(() => this.schedule());
      for (let el: HTMLElement | null = this.host.nativeElement; el; el = el.parentElement) {
        observer.observe(el);
      }
      this.destroyRef.onDestroy(() => {
        observer.disconnect();
        cancelAnimationFrame(this.frame);
      });
      this.measure();
    });
  }

  protected schedule(): void {
    if (this.frame) return;
    this.frame = requestAnimationFrame(() => {
      this.frame = 0;
      this.measure();
    });
  }

  private measure(): void {
    const box = this.table.wrapperViewChild()?.nativeElement as HTMLElement | undefined;
    if (!box) return;
    const scroller = box.getBoundingClientRect();
    const end = this.bounds().getBoundingClientRect();
    const top = scroller.top + window.scrollY;
    const after = end.bottom - scroller.bottom + this.bottomEdge();
    const viewport = document.documentElement.clientHeight;
    this.measured.set(`${fitHeight(viewport, top, after, this.floor())}px`);
  }

  /**
   * The padding and border the page keeps under {@link bounds}, read from the ancestors rather than
   * set as a number: `main` pads in rem, so a fixed 16px was right at the default size and short by
   * the difference at any other — 4px at a 20px root font, which the page then scrolled by.
   */
  private bottomEdge(): number {
    let edge = 0;
    for (let el = this.bounds().parentElement; el; el = el.parentElement) {
      const style = getComputedStyle(el);
      edge += Number.parseFloat(style.paddingBottom) + Number.parseFloat(style.borderBottomWidth);
    }
    return edge;
  }
}
