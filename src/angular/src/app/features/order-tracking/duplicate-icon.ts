import {
  Component,
  computed,
  DOCUMENT,
  effect,
  ElementRef,
  inject,
  input,
  viewChild,
  type Signal,
} from '@angular/core';
import type { OrderLinkDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { closePopoverOnEscape } from '@shared/ui';
import { Popover } from 'primeng/popover';

/**
 * "Mükerrer olabilir": a warning-coloured icon on an order that may be the same purchase taken twice, which names the
 * other order(s) — "Mükerrer olabilir: #1006, #1010". The user's call: an icon, never a sentence on every order. The
 * orders list, the order drawer, the customers page and the customer drawer all draw this one.
 *
 * <p><b>A tap opens it, as `app-explain` does.</b> A hover tooltip never stays on a phone — PrimeNG's hides on the
 * click a tap ends in — so the words open in a popover on the tap (or the click), and close on a press elsewhere
 * ({@link closePopoverOnPressOutside}) or Escape; Escape closes only them, never the drawer they sit in
 * ({@link closePopoverOnEscape}).</p>
 *
 * <p><b>A control of its own.</b> The tap is for the icon, yet it is not stopped there: PrimeNG closes an open popover
 * from a click on the page, and a stopped tap would leave one icon's words open under the next one's. A row the icon
 * sits on, which opens something on a click, ignores a click from inside it ({@link fromDuplicateIcon}). The
 * button's label carries the same words for a screen reader; nothing else points at the popover's text, so they are
 * not read twice.</p>
 *
 * <p>Drawn only where there are duplicates (`@if (order.duplicates.length)` at the call site): a list of fifty orders
 * would otherwise carry fifty idle popovers.</p>
 */
@Component({
  selector: 'app-duplicate-icon',
  imports: [Popover],
  template: `
    @if (label(); as text) {
      <button
        #trigger
        type="button"
        class="text-accent-warn focus-visible:ring-primary-500 -my-1 inline-flex shrink-0 cursor-pointer items-center rounded-full p-1 align-middle focus-visible:ring-2 focus-visible:outline-none"
        [attr.aria-label]="text"
        (click)="toggle($event)"
      >
        <i class="pi pi-clone" aria-hidden="true"></i>
      </button>
    }
    <p-popover #popover>
      <p class="text-color w-max max-w-[min(20rem,calc(100vw-2rem))] text-sm">{{ label() }}</p>
    </p-popover>
  `,
})
export class DuplicateIcon {
  protected readonly t = injectT();

  /** The other orders this one may duplicate; none draws nothing. */
  readonly duplicates = input.required<OrderLinkDto[]>();

  protected readonly label = computed(() => {
    const others = this.duplicates();
    if (!others.length) return null;
    return this.t('orderTracking.duplicate.icon', {
      numbers: others.map((other) => `#${other.number}`).join(', '),
    });
  });

  private readonly popover = viewChild.required(Popover);
  private readonly trigger = viewChild<ElementRef<HTMLElement>>('trigger');

  constructor() {
    closePopoverOnEscape(this.popover);
    closePopoverOnPressOutside(this.popover, this.trigger);
  }

  protected toggle(event: MouseEvent): void {
    this.popover().toggle(event);
  }
}

/**
 * A press anywhere but the icon and its words closes them.
 *
 * <p>PrimeNG closes a popover from a click that reaches the document; on a phone a row tap opens the order's drawer
 * and that click never arrived, so the words stayed open under the drawer. While they are open the press is taken on
 * the way down (capture phase), so nothing the page does with it can keep it from them; it is not stopped, and goes on
 * to the row. A press on the icon is left to its own toggle.</p>
 */
function closePopoverOnPressOutside(
  popover: Signal<Popover>,
  trigger: Signal<ElementRef<HTMLElement> | undefined>,
): void {
  const document = inject(DOCUMENT);
  effect((onCleanup) => {
    const open = popover();
    if (!open.overlayVisible()) return;
    const closeOutside = (event: Event) => {
      const at = event.target;
      const inside =
        at instanceof Node &&
        (trigger()?.nativeElement.contains(at) || open.container?.contains(at) === true);
      if (!inside) open.hide();
    };
    document.addEventListener('pointerdown', closeOutside, { capture: true });
    onCleanup(() => document.removeEventListener('pointerdown', closeOutside, { capture: true }));
  });
}

/**
 * Whether a click came from inside a duplicate icon — what a row that opens on a click asks first, so a tap on the
 * icon opens its words and not the row under it.
 */
export function fromDuplicateIcon(event: Event): boolean {
  return event.target instanceof Element && event.target.closest('app-duplicate-icon') !== null;
}
