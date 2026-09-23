import { Component, computed, input, output } from '@angular/core';
import { injectT } from '@core/i18n';
import {
  injectQuantityInput,
  isSameValuable,
  type QuantityInput,
  type ValuableNamer,
  type ValuableRef,
} from '@shared/valuables/valuable';
import { ButtonDirective } from 'primeng/button';
import { type ValuableKey, valuableFromKey } from '../valuable-select/valuable-key';

/** A valuable and how much of it, added to a drawer entry — beside the words the list shows it in. */
export interface ValuableLine {
  readonly ref: ValuableRef;
  readonly quantity: number;
  readonly label: string;
  readonly quantityLabel: string;
}

/** The line a picked valuable and a typed quantity make, or the i18n key of why they make none. */
export type StagedLine = { readonly line: ValuableLine } | { readonly error: string };

/**
 * Turns what is in the picker into a line for the list.
 *
 * <p><b>The same valuable twice is refused, not summed.</b> Two lines of "3 çeyrek" and "2 çeyrek" are
 * far more often a double tap than a deliberate five, and the server refuses the pair anyway.</p>
 */
export function stageLine(
  namer: ValuableNamer,
  lines: readonly ValuableLine[],
  key: ValuableKey | null,
  quantity: number | null,
): StagedLine {
  if (key === null) return { error: 'valuable.lines.pickValuable' };
  if (quantity === null || quantity <= 0) return { error: 'valuable.lines.quantityRequired' };

  const ref = valuableFromKey(key);

  if (lines.some((line) => isSameValuable(line.ref, ref))) return { error: 'valuable.lines.duplicate' };

  return {
    line: { ref, quantity, label: namer.label(ref), quantityLabel: namer.quantity(ref, quantity) },
  };
}

/**
 * The lines an entry sends: those already added, and the one still in the picker when it is whole.
 *
 * <p>A jeweler recording one valuable picks it, types the amount and saves — pressing "ekle" first for
 * a list of one would be a step that only exists for the screen. A picker half filled in is the form's
 * to refuse, before this is ever asked.</p>
 */
export function linesToSend(
  namer: ValuableNamer,
  lines: readonly ValuableLine[],
  key: ValuableKey | null,
  quantity: number | null,
): ValuableLine[] {
  if (key === null || quantity === null) return [...lines];

  const staged = stageLine(namer, lines, key, quantity);

  return 'line' in staged ? [...lines, staged.line] : [...lines];
}

/**
 * The quantity box for whatever the picker holds — pieces for a coin, grams for metal, the banknote's
 * own currency for cash — and a plain number while nothing is picked, rather than a unit that would
 * name a valuable nobody chose.
 */
export function injectPickedQuantityInput(key: () => ValuableKey | null): QuantityInput {
  const picked = computed(() => {
    const value = key();

    return value === null ? null : valuableFromKey(value);
  });

  return injectQuantityInput(
    () => picked()?.kind ?? 'Cash',
    () => picked()?.currency ?? null,
  );
}

/**
 * What has been added to an entry so far, each line removable.
 *
 * <p>Sits above the picker that adds to it: on a phone the list is what the jeweler checks before
 * saving, so it must not sit below the fold.</p>
 */
@Component({
  selector: 'app-valuable-line-list',
  imports: [ButtonDirective],
  templateUrl: './valuable-lines.html',
  // No box of its own: an empty list must not take a slot in the dialog's gap rhythm, which left a
  // double gap above the picker until the first line was added.
  host: { class: 'contents' },
})
export class ValuableLineList {
  protected readonly t = injectT();

  readonly lines = input.required<readonly ValuableLine[]>();
  readonly remove = output<number>();
}
