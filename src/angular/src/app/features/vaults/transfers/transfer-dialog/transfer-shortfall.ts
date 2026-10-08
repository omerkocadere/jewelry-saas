import {
  stockLess,
  tallyOf,
  type ValuableRef,
  type ValuableStock,
} from '@shared/valuables/valuable';

/**
 * The first valuable on a transfer's list that the source drawer cannot cover, and by how much — or
 * null.
 *
 * <p><b>What the palette's cap cannot see.</b> The tiles stop at what the chosen drawer holds, but a
 * list outlives the choice: the seller adds three çeyrek, then changes the sending drawer to one that
 * holds none. Nothing on the list was ever refused, so it is checked whole against the drawer it now
 * leaves — said before "gönder" rather than by the server after it.</p>
 *
 * <p>A valuable carried by several lines draws on one balance, so the lines are tallied first.</p>
 *
 * @param held What the source drawer holds.
 * @param lines The transfer's lines, as positive magnitudes.
 */
export function transferShortfall(
  held: ValuableStock,
  lines: readonly { readonly ref: ValuableRef; readonly quantity: number }[],
): { ref: ValuableRef; missing: number } | null {
  const left = stockLess(
    held,
    tallyOf(lines, (line) => line.ref),
  );

  for (const { ref } of lines) {
    const rest = left.quantityOf(ref);
    if (rest < 0) return { ref, missing: -rest };
  }

  return null;
}
