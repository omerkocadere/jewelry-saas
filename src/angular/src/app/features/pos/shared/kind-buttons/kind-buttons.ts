import { Component, input, output } from '@angular/core';
import { ButtonDirective } from 'primeng/button';

/** One button in the grid: what it picks, what it says, the icon over the label, and whether it may
 *  be pressed at all. */
export interface KindButton<T extends string> {
  readonly value: T;
  readonly label: string;
  readonly icon: string;
  /** Greyed and unpressable — the sell grid marks a substance the drawer holds none of. */
  readonly disabled?: boolean;
}

/**
 * The grid of kind buttons both baskets are opened from.
 *
 * <p>One component because the two baskets ask the same question about the same substances — the
 * left one just used to ask it through a dropdown inside a dialog, which cost three taps for what
 * this does in one. What differs between them is the list, not the interaction.</p>
 *
 * <p><b>Three across at 375 px, not four.</b> Four fits the touch target and then truncates
 * "Sarrafiye" and "Gram Altın" to "Sarra…", and a button nobody can read is a button pressed
 * wrongly. The rule lives here so one basket cannot drift from the other.</p>
 *
 * <p>Generic over the kind so each basket keeps its own enum: the items grid emits a
 * `ValuableKind` and the tenders grid a `TenderKind`, and neither can be handed the other's.</p>
 */
@Component({
  selector: 'app-kind-buttons',
  imports: [ButtonDirective],
  templateUrl: './kind-buttons.html',
})
export class KindButtons<T extends string> {
  readonly options = input.required<readonly KindButton<T>[]>();

  readonly picked = output<T>();
}
