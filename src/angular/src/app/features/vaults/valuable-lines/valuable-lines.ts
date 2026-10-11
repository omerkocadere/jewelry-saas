import { Component, input, output } from '@angular/core';
import { injectT } from '@core/i18n';
import {
  enteredQuantity,
  isCountedInPieces,
  isSameValuable,
  steppedQuantity,
  type ValuableEntry,
  type ValuableNamer,
  type ValuableRef,
} from '@shared/valuables/valuable';
import { ButtonDirective } from 'primeng/button';

/** A valuable and how much of it on a drawer entry — beside the words the list shows it in. */
export interface ValuableLine {
  readonly ref: ValuableRef;
  readonly quantity: number;
  readonly label: string;
  readonly quantityLabel: string;
}

/** A −/+ pressed on a line, by its index in the list. */
export interface LineStep {
  readonly index: number;
  readonly delta: 1 | -1;
}

/**
 * The list after a palette entry — the same rule the POS basket follows, from the same
 * {@link enteredQuantity}.
 *
 * <p><b>One line per valuable.</b> A coin tapped again is one more on its own line, in the place it
 * already holds; a weight or an amount is typed whole and replaces the line's. Two lines of the same
 * valuable are what the server refuses, and they are no longer something the screen can build — which
 * is also why the palette's badges are simply `tallyOf` over these lines.</p>
 */
export function enterLine(
  lines: readonly ValuableLine[],
  entry: ValuableEntry,
  namer: ValuableNamer,
): ValuableLine[] {
  const index = lines.findIndex((line) => isSameValuable(line.ref, entry.ref));

  if (index === -1) return [...lines, lineOf(entry.ref, entry.quantity, namer)];

  const quantity = enteredQuantity(lines[index].quantity, entry);

  return lines.map((line, i) => (i === index ? lineOf(line.ref, quantity, namer) : line));
}

/** One piece more or less on a line — never below one; taking a line away is its cross. */
export function stepLine(
  lines: readonly ValuableLine[],
  index: number,
  delta: 1 | -1,
  namer: ValuableNamer,
): ValuableLine[] {
  return lines.map((line, i) =>
    i === index ? lineOf(line.ref, steppedQuantity(line.quantity, delta), namer) : line,
  );
}

/** One line, named and counted the way the list prints it. */
export function lineOf(ref: ValuableRef, quantity: number, namer: ValuableNamer): ValuableLine {
  return { ref, quantity, label: namer.label(ref), quantityLabel: namer.quantity(ref, quantity) };
}

/**
 * What has been added to a drawer entry so far — each line removable, a counted one steppable.
 *
 * <p>Under the tray that fills it, so the seller watches each tap land; on a phone it is what they
 * check before saving.</p>
 */
@Component({
  selector: 'app-valuable-line-list',
  imports: [ButtonDirective],
  templateUrl: './valuable-lines.html',
  // No box of its own: an empty list must not take a slot in the dialog's gap rhythm.
  host: { class: 'contents' },
})
export class ValuableLineList {
  protected readonly t = injectT();
  protected readonly counted = (line: ValuableLine) => isCountedInPieces(line.ref.kind);

  readonly lines = input.required<readonly ValuableLine[]>();
  readonly remove = output<number>();
  /** A weighed or money line asked to be corrected — a counted one has its −/+ instead. */
  readonly edit = output<number>();
  readonly step = output<LineStep>();
}
