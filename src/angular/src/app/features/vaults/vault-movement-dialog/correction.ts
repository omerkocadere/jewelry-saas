import type { VaultMovementType } from '@core/api/models';
import {
  stockLess,
  tallyOf,
  type ValuableRef,
  type ValuableStock,
} from '@shared/valuables/valuable';
import type { HandTypedEntry } from '../vault-movements/transaction-rows';

/**
 * The arithmetic behind "Düzelt": what the drawer holds once the wrong entry is taken back, and what
 * the right one may not leave it short of.
 *
 * Here rather than on the dialog for the reason `pulse-metrics.ts` sits beside the pulse strip: every
 * branch below decides whether a save is refused, and a spec pins that without rendering a dialog.
 */

/** The types that take out of the drawer — the only ones whose lines are capped by what it holds. */
export const TAKES_OUT: ReadonlySet<VaultMovementType> = new Set(['Withdrawal', 'Expense']);

/**
 * The drawer as it will stand once `entry` is taken back: what it put in is no longer there to give,
 * and what it took out is. The drawer as it stands, for an ordinary entry.
 */
export function withoutEntry(held: ValuableStock, entry: HandTypedEntry | null): ValuableStock {
  if (entry === null) return held;

  // What the entry added to the drawer — negative where it took out, so taking it back gives that back.
  const sign = TAKES_OUT.has(entry.movementType) ? -1 : 1;
  const added = entry.lines.map(({ ref, quantity }) => ({ ref, quantity: sign * quantity }));

  return stockLess(
    held,
    tallyOf(added, (line) => line.ref),
  );
}

/**
 * A valuable of the wrong entry the drawer could not cover once the correction is saved, and by how
 * much — or null.
 *
 * <p><b>What the cap on a departure cannot see.</b> Taking back a ₺5.000 deposit takes ₺5.000 out,
 * whatever the new entry is. Corrected to a ₺500 deposit on a drawer that has since spent down to
 * ₺200, the save nets to −₺4.300 and the server refuses it — on what reads to the jeweler as a
 * deposit. So every valuable the wrong entry moved is checked: what the drawer holds after the undo,
 * plus what the new entry puts in. A valuable the new entry takes out is left to the cap where it is
 * typed, which already names the limit.</p>
 *
 * @param settled The drawer after the undo — {@link withoutEntry}.
 * @param sent The new entry's lines, as positive magnitudes.
 * @param takesOut Whether the new entry is a departure.
 */
export function correctionShortfall(
  settled: ValuableStock,
  entry: HandTypedEntry,
  sent: readonly { readonly ref: ValuableRef; readonly quantity: number }[],
  takesOut: boolean,
): { ref: ValuableRef; missing: number } | null {
  const typed = tallyOf(sent, (line) => line.ref);

  for (const { ref } of entry.lines) {
    if (takesOut && typed.quantityOf(ref) > 0) continue;

    const left = settled.quantityOf(ref) + (takesOut ? 0 : typed.quantityOf(ref));
    if (left < 0) return { ref, missing: -left };
  }

  return null;
}
