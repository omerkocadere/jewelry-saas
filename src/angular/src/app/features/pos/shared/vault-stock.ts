import type { ValuableKind, VaultSummaryDto } from '@core/api/models';
import {
  canBeHandedOut,
  holdingsOf,
  kindsWithStock,
  stockLess,
  tallyOf,
  type ValuableStock,
} from '@shared/valuables/valuable';
import { itemAsset, type DraftItem } from './sale-draft';

/**
 * What the drawer can still hand out: what it holds, less what the basket has already promised.
 *
 * <p><b>The subtraction is the point.</b> A drawer with three çeyrek and two already in the basket can
 * give one more. Checking against the raw balance would let a seller build a basket the fiş then
 * refuses with `Vault.InsufficientQuantity` — a 409 that arrives after every line is entered, which is
 * exactly the moment it is most expensive to meet.</p>
 *
 * <p><b>Barcoded product lines are skipped.</b> A `Product` is a piece of stock, not a drawer holding:
 * completing a sale marks it sold and posts no movement, so it was never in a balance row to take out
 * of one (`CompleteSaleDocumentCommand` — the `item.Asset is not { }` branch).</p>
 *
 * <p>Rebuilt on every basket edit rather than cached: it closes over two signals' values and holds no
 * state of its own, so the cheapest correct thing is a fresh one.</p>
 */
export function vaultStock(
  vault: VaultSummaryDto | null,
  basket: readonly DraftItem[],
): ValuableStock {
  return stockLess(holdingsOf(vault), tallyOf(basket, itemAsset));
}

/**
 * Which substances the drawer can still give out at all.
 *
 * <p>The button grid's gate, and deliberately coarser than {@link vaultStock}: a kind covers a whole
 * family — every minted coin — so "no Reşat" is emphatically not "no sarrafiye". Only a kind with
 * nothing left in any of its rows is closed off, which is the one case where pressing the button could
 * lead to a dialog with no reachable answer in it.</p>
 *
 * <p>Only rows the counter hands out count: a drawer of 22 ayar and nothing else has no gold to give,
 * since gold goes over a fiş at 24 ayar alone ({@link canBeHandedOut}).</p>
 */
export function kindsInStock(
  vault: VaultSummaryDto | null,
  basket: readonly DraftItem[],
): ReadonlySet<ValuableKind> {
  if (vault === null) return new Set();

  return kindsWithStock(
    vaultStock(vault, basket),
    vault.holdings.map((row) => row.asset).filter(canBeHandedOut),
  );
}
