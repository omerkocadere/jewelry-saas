import { inject } from '@angular/core';
import { maxError, minError, requiredError } from '@angular/forms/signals';
import { ValidationMessage } from './validation-message';

/** What a number box that is on no form may hold. */
export interface NumberBounds {
  /** The least the figure may be. */
  readonly least?: number;
  /** The most it may be. */
  readonly most?: number;
  /**
   * An emptied box is refused too, as a form's `required` refuses one. Off unless asked for: an empty
   * box often has a meaning of its own — nothing typed yet, or none at all.
   */
  readonly required?: boolean;
}

/** Why a figure is refused, in words — or null where it is in order. */
export type BoundRefusal = (
  typed: number | null,
  bounds: NumberBounds,
  label: () => string,
) => string | null;

/**
 * {@link atLeast} / {@link atMost} for a number box that is on no form — an `ngModel` box.
 *
 * <p><b>Why such a box needs this.</b> PrimeNG's `InputNumber` keeps to a `[min]` / `[max]` by moving
 * the figure: as focus leaves it, and on Enter, a figure outside the bound becomes the bound, and
 * whatever reads the box is handed a figure nobody typed — a cache cleared for tenant 1 by an admin
 * who typed 0, a commission of 150 stored as 99,99. So the box is told `[min]="0"` and nothing else,
 * which only keeps the minus sign out, and what reads its figure asks here first.</p>
 *
 * <p>The answer is the sentence a form's own rule says for the same figure — `validation.min`,
 * `validation.max`, `validation.required`, the bound printed as the locale writes a number — so a box
 * on no form refuses in the words a box on one does, and a new box needs no string of its own.</p>
 *
 * ```ts
 * readonly #refusal = injectBoundRefusal();
 *
 * protected readonly copiesRefusal = computed(() =>
 *   this.#refusal(this.copies(), { least: 1, most: 5 }, () => this.t('labels.printCount')),
 * );
 * ```
 *
 * ```html
 * <p-inputnumber [(ngModel)]="copies" [min]="0" [invalid]="copiesRefusal() !== null" />
 * @if (copiesRefusal(); as refusal) {
 *   <p-message severity="error" size="small" variant="simple">{{ refusal }}</p-message>
 * }
 * ```
 *
 * And whatever acts on the figure — a save, a send, a lookup — does nothing while there is a refusal.
 *
 * `label` names the box, as `<app-field-error [label]>` does, and is asked for only where there is
 * something to say: a row of boxes read on every pass translates no name while it is in order.
 *
 * Called in an injection context, like `injectT`.
 */
export function injectBoundRefusal(): BoundRefusal {
  const validation = inject(ValidationMessage);

  return (typed, bounds, label) => {
    const crossed = boundError(typed, bounds);

    return crossed ? validation.resolve(crossed, label()) : null;
  };
}

/** The rule a figure breaks, as the error Angular's own validator raises for it. */
function boundError(typed: number | null, { least, most, required }: NumberBounds) {
  if (typed === null || Number.isNaN(typed)) return required ? requiredError() : undefined;
  if (least !== undefined && typed < least) return minError(least);
  if (most !== undefined && typed > most) return maxError(most);

  return undefined;
}
