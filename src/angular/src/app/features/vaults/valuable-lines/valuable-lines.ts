import { Component, input, output } from '@angular/core';
import { injectT } from '@core/i18n';
import { roundAwayFromZero } from '@shared/money';
import {
  isCountedInPieces,
  isSameValuable,
  type ValuableEntry,
  type ValuableNamer,
  type ValuableRef,
  type ValuableStock,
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
 * The list after a palette entry — the same rule the POS basket follows.
 *
 * <p><b>One line per valuable.</b> A coin tapped again is one more on its own line, in the place it
 * already holds; a weight or an amount is typed whole and replaces the line's. Two lines of the same
 * valuable are what the server refuses, and they are no longer something the screen can build.</p>
 */
export function enterLine(
  lines: readonly ValuableLine[],
  entry: ValuableEntry,
  namer: ValuableNamer,
): ValuableLine[] {
  const index = lines.findIndex((line) => isSameValuable(line.ref, entry.ref));

  if (index === -1) return [...lines, lineOf(entry.ref, entry.quantity, namer)];

  const current = lines[index].quantity;
  const quantity = entry.replace ? entry.quantity : roundAwayFromZero(current + entry.quantity, 2);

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
    i === index ? lineOf(line.ref, Math.max(1, line.quantity + delta), namer) : line,
  );
}

/** How much of each valuable the list holds — the badges on the palette's tiles. */
export function linesTally(lines: readonly ValuableLine[]): ValuableStock {
  return {
    quantityOf: (ref) => lines.find((line) => isSameValuable(line.ref, ref))?.quantity ?? 0,
  };
}

function lineOf(ref: ValuableRef, quantity: number, namer: ValuableNamer): ValuableLine {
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
  readonly step = output<LineStep>();
}
