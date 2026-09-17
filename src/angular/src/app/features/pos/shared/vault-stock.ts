import type { ValuableKind, VaultSummaryDto } from '@core/api/models';
import { isSameValuable, type ValuableRef, type ValuableStock } from '@shared/valuables/valuable';
import { round, type DraftItem } from './sale-draft';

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
  return {
    quantityOf: (ref) => round(onHand(vault, ref) - promised(basket, ref)),
  };
}

/**
 * Which substances the drawer can still give out at all.
 *
 * <p>The button grid's gate, and deliberately coarser than {@link vaultStock}: a kind covers a whole
 * family — every karat of scrap, every minted coin — so "no 24K scrap" is emphatically not "no
 * scrap". Only a kind with nothing left in any of its rows is closed off, which is the one case where
 * pressing the button could lead to a dialog with no reachable answer in it.</p>
 */
export function kindsInStock(
  vault: VaultSummaryDto | null,
  basket: readonly DraftItem[],
): ReadonlySet<ValuableKind> {
  const kinds = new Set<ValuableKind>();

  if (vault === null) return kinds;

  const stock = vaultStock(vault, basket);

  for (const { asset } of vault.holdings) {
    if (stock.quantityOf(asset) > 0) kinds.add(asset.kind);
  }

  return kinds;
}

/** What the drawer's own balance says, before the basket is counted against it. */
function onHand(vault: VaultSummaryDto | null, ref: ValuableRef): number {
  return vault?.holdings.find((row) => isSameValuable(row.asset, ref))?.quantity ?? 0;
}

/** How much of this valuable the basket has already spoken for. */
function promised(basket: readonly DraftItem[], ref: ValuableRef): number {
  let total = 0;

  for (const line of basket) {
    // `kind === null` is the same fact as `productId !== null` — a barcoded line carries no valuable
    // — but both are tested because the type says they are two independent nullables.
    if (line.productId !== null || line.kind === null) continue;

    const asset: ValuableRef = {
      kind: line.kind,
      currency: line.currency,
      purity: line.purity,
      goldCoinId: line.goldCoinId,
    };

    if (isSameValuable(asset, ref)) total += line.quantity;
  }

  return total;
}
