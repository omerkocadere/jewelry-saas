import { Component, computed, input } from '@angular/core';
import { FinePipe } from '@shared/money';
import { Explain } from '@shared/ui';
import { registersHeld } from '../register-figures';

/**
 * A holdings card's heading: what the card is, and the has it adds up to — one line per register it
 * holds.
 *
 * <p><b>The figure carries no label</b>, so it is read as "what this card adds up to". That is why it
 * prints the registers held rather than always gold: gold alone told a silver tenant it held
 * "0,000 has", and a cash-only drawer the same. And why a withheld figure prints nothing at all — the
 * shelf's has spends each piece's işçilik, which a reader who may not see what the tenant paid does not
 * get, and a heading that turned that into 0,000 would be the dishonest half of an honest gate. The
 * rows under it keep their pieces and grams either way.</p>
 *
 * <p>The drawers' card and the shelves' card both open with it, so it is drawn once. The registers sit
 * on one line where the card has room for them — two stacked lines made the shelves' rows start lower
 * than the drawers' beside them — and wrap onto a second on a phone.</p>
 */
@Component({
  selector: 'app-register-heading',
  imports: [Explain, FinePipe],
  host: { class: 'flex items-baseline justify-between gap-3' },
  template: `
    <h2 class="text-base font-semibold">{{ title() }}<app-explain [key]="helpKey()" /></h2>
    @if (registers().length > 0) {
      <span class="flex min-w-0 flex-wrap justify-end gap-x-3 text-right">
        @for (register of registers(); track register.unit) {
          <span class="text-base font-semibold whitespace-nowrap tabular-nums">
            {{ register.value | fine: register.unit }}
          </span>
        }
      </span>
    }
  `,
})
export class RegisterHeading {
  readonly title = input.required<string>();

  /** The "?" beside the title. */
  readonly helpKey = input.required<string>();

  /** The card's has in each register; null where it is withheld. */
  readonly gold = input.required<number | null>();
  readonly silver = input.required<number | null>();

  protected readonly registers = computed(() => registersHeld(this.gold(), this.silver()));
}
