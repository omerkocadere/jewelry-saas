import { DatePipe, NgTemplateOutlet } from '@angular/common';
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
import type { DuplicateOrderDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { NavigationStore } from '@core/state';
import { closePopoverOnEscape } from '@shared/ui';
import { Popover } from 'primeng/popover';
import { Tooltip } from 'primeng/tooltip';

/** The icon's look — also the customers page's "Mükerrer olabilir" link, which opens their flagged orders instead. */
export const DUPLICATE_ICON_CLASS =
  'text-accent-warn focus-visible:ring-primary-500 -my-1 inline-flex shrink-0 cursor-pointer items-center rounded-full p-1 align-middle focus-visible:ring-2 focus-visible:outline-none';

/**
 * "Mükerrer olabilir": a warning-coloured icon on an order that may be the same purchase taken twice. Its words name
 * each other order on a line of its own — "#666  18.10.2026  Hazırlanıyor": the number, the day it was placed and where
 * it stands — under "Mükerrer olabilir". The user's call: an icon, never a sentence on every order. The orders list,
 * the order drawer, the customers page and the customer drawer all draw this one.
 *
 * <p><b>A desk hovers, a phone taps</b> ({@link NavigationStore.isMobile}). At a desk the words are PrimeNG's tooltip,
 * on hover and on keyboard focus, and a click on the icon adds nothing. A phone has no hover, and PrimeNG's tooltip
 * hides on the click a tap ends in, so there the words open in a popover on the tap, and close on a press elsewhere
 * ({@link closePopoverOnPressOutside}) or Escape; Escape closes only them, never the drawer they sit in
 * ({@link closePopoverOnEscape}). Both draw the one template, so the two never word it differently.</p>
 *
 * <p><b>A control of its own.</b> The tap is for the icon, yet it is not stopped there: PrimeNG closes an open popover
 * from a click on the page, and a stopped tap would leave one icon's words open under the next one's. A row the icon
 * sits on, which opens something on a click, ignores a click from inside it ({@link fromDuplicateIcon}). The
 * button's label carries the numbers for a screen reader; nothing else points at the words, so they are not read
 * twice.</p>
 *
 * <p>Drawn only where there are duplicates (`@if (order.duplicates.length)` at the call site): a list of fifty orders
 * would otherwise carry fifty idle popovers.</p>
 */
@Component({
  selector: 'app-duplicate-icon',
  imports: [DatePipe, NgTemplateOutlet, Popover, Tooltip],
  template: `
    @if (label(); as text) {
      @if (nav.isMobile()) {
        <button
          #trigger
          type="button"
          [class]="iconClass"
          [attr.aria-label]="text"
          (click)="toggle($event)"
        >
          <i class="pi pi-clone" aria-hidden="true"></i>
        </button>
      } @else {
        <!-- The tooltip's own width token, set on the tooltip itself: a line of three parts does not fit its 12.5rem,
             and a variable set on the element wins over the one it would inherit. -->
        <button
          type="button"
          [class]="iconClass"
          [attr.aria-label]="text"
          [pTooltip]="words"
          tooltipPosition="top"
          tooltipEvent="both"
          tooltipStyleClass="[--p-tooltip-max-width:min(24rem,calc(100vw-2rem))]"
        >
          <i class="pi pi-clone" aria-hidden="true"></i>
        </button>
      }
    }
    <ng-template #words>
      <div class="flex flex-col gap-1 text-sm">
        <span data-title class="font-medium">{{ t('orderTracking.duplicate.title') }}</span>
        <!-- Columns, not a joined string: the parts line up from one order to the next, and need no separator. -->
        <div class="grid grid-cols-[auto_auto_auto] gap-x-3 gap-y-0.5 tabular-nums">
          @for (other of duplicates(); track other.id) {
            <div data-line class="col-span-3 grid grid-cols-subgrid">
              <span>#{{ other.number }}</span>
              <span>{{ other.orderedAt | date: 'dd.MM.yyyy' }}</span>
              <span>{{ t('orderTracking.status.' + other.status) }}</span>
            </div>
          }
        </div>
      </div>
    </ng-template>
    <p-popover #popover>
      <div class="text-color w-max max-w-[min(20rem,calc(100vw-2rem))]">
        <ng-container [ngTemplateOutlet]="words" />
      </div>
    </p-popover>
  `,
})
export class DuplicateIcon {
  protected readonly t = injectT();
  protected readonly nav = inject(NavigationStore);

  /** The other orders this one may duplicate, newest first; none draws nothing. */
  readonly duplicates = input.required<DuplicateOrderDto[]>();

  protected readonly iconClass = DUPLICATE_ICON_CLASS;

  /** The button's accessible name: the numbers — the words are for the eye. */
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
