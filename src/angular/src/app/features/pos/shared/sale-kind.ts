import type { MetalType, PricingMode, SaleKind, ValuableKind } from '@core/api/models';

/**
 * The counter's copy of `SaleKinds` — which kind of fiş a line forces, so the basket can refuse a
 * line of another kind before the server does.
 *
 * <p><b>A fiş is of exactly one kind.</b> A gold fiş earns has altın, a silver fiş has gümüş, and a
 * watch earns money in its own currency; a basket that mixes them has a profit in no unit, and
 * `CompleteSaleDocumentCommand` refuses it with `Sale.MixedKinds`. The seller should hear that when
 * the second line goes in, not after the customer has been told the sale is done.</p>
 *
 * <p><b>A mirror, never the authority.</b> The server classifies again from its own product rows, and
 * its answer stands. Every function here states the same rule as its backend namesake, so the two
 * cannot disagree about a basket either of them can see.</p>
 *
 * <p>Money constrains nothing — banknotes, a card slip and a residual in money fit any fiş — which is
 * why every function here can answer null.</p>
 */

/**
 * What a barcoded piece requires. The client half of `SaleKinds.OfProduct`.
 *
 * <p>A gram-based piece with no metal on its card constrains nothing: the server lets it through
 * unvalued rather than closing the counter over a stale row, and so does this.</p>
 */
export function kindOfProduct(
  pricingMode: PricingMode,
  metal: MetalType | null | undefined,
): SaleKind | null {
  if (pricingMode === 'FixedCost') return 'FixedCost';
  if (metal === 'Gold') return 'Gold';
  if (metal === 'Silver') return 'Silver';

  return null;
}

/**
 * What an unbarcoded valuable requires — off the drawer or over the counter. The client half of
 * `SaleKinds.OfValuable`, and of `OfTender` once a tender is read by its substance.
 */
export function kindOfValuable(kind: ValuableKind): SaleKind | null {
  switch (kind) {
    case 'GoldCoin':
    case 'ScrapGold':
    case 'GoldBar':
    case 'GoldJewelry':
      return 'Gold';
    case 'SilverBar':
      return 'Silver';
    case 'Cash':
      return null;
  }
}

/**
 * Whether a line of `incoming` kind may join a basket that is already `current`.
 *
 * <p>Either side answering null fits: an empty or money-only basket takes anything, and money fits any
 * basket.</p>
 */
export function fitsKind(current: SaleKind | null, incoming: SaleKind | null): boolean {
  return current === null || incoming === null || current === incoming;
}
