import { Component, input, output } from '@angular/core';
import { ButtonDirective } from 'primeng/button';

/**
 * One of the chips over a list of the order panel — the orders': "N arama günü geldi", "N olası mükerrer", "N sipariş
 * çakışıyor", "N iptal siparişte DHL kargosu var"; the Kargolar page's: "N kargoda tutar farkı": a count over the whole
 * tenant that opens those rows alone with one press.
 *
 * <p><b>Alike by construction.</b> They behave the same on purpose, and one component is how they stay that way.
 * Outlined while the list does not show those orders; filled, with a ✕, while it does — the chip stays, as the way to
 * let go of them, and pressed again it does. The number is always the whole tenant's, never what a filter narrowed, and the
 * chip is drawn while there is something to count <em>or</em> it is pressed.</p>
 *
 * <p>The parent owns what a press does ({@link pressed}) and the words ({@link label}, already counted): the chip knows
 * neither the filter nor the language.</p>
 */
@Component({
  selector: 'app-order-count-chip',
  imports: [ButtonDirective],
  // The button is the flex item of the row it sits in, not this element: an empty one must not leave a gap behind it.
  host: { class: 'contents' },
  template: `
    @if (count() || on()) {
      <button
        pButton
        type="button"
        size="small"
        [severity]="severity()"
        [outlined]="!on()"
        [attr.aria-pressed]="on()"
        [attr.data-testid]="testId()"
        (click)="pressed.emit()"
      >
        <i [class]="icon()" aria-hidden="true"></i>
        <span>{{ label() }}</span>
        @if (on()) {
          <i class="pi pi-times" aria-hidden="true"></i>
        }
      </button>
    }
  `,
})
export class OrderCountChip {
  /** The whole tenant's count; with none and the chip not pressed, nothing is drawn. */
  readonly count = input.required<number>();

  /** The list shows these orders: the chip is pressed. */
  readonly on = input.required<boolean>();

  /** What the chip says — the count already in it. */
  readonly label = input.required<string>();

  /** The icon's PrimeIcons classes. */
  readonly icon = input.required<string>();

  readonly severity = input.required<'info' | 'warn' | 'danger'>();

  /** The button's `data-testid`, for the specs. */
  readonly testId = input.required<string>();

  /** The chip was pressed: open these orders alone, or let go of them. */
  readonly pressed = output<void>();
}
