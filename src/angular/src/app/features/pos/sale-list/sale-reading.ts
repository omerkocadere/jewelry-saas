import type { SaleDocumentListItemDto } from '@core/api/models';
import { NEGLIGIBLE_FINE_GRAMS } from '@shared/money';

/**
 * Which way a fiş went in metal.
 *
 * <p><b>The money totals cannot answer this and the list used to ask them.</b> A fiş that closed has
 * <c>itemsTotal === tendersTotal</c> — ₺42.000 either side for a ring sold, ₺60.000 either side for a
 * hurda bought — because the cash the shop hands over is an item like any other. Printing the pair
 * therefore said the same thing about both deals, twice. The metal is what differs.</p>
 */
export type SaleDirection =
  /** Metal came in — a purchase, or a trade-in worth more than the piece taken away. */
  | 'in'
  /** Metal went out. The ordinary sale, and the shape of every good selling day. */
  | 'out'
  /** Metal crossed both ways and balanced: a swap. Not the same fact as no metal at all. */
  | 'even'
  /** No metal on either side — a cash collection, a payout, a fiş settled entirely in money. */
  | 'cash';

/**
 * Which way the has went, read off <c>in − out</c> with anything that prints as "0,00" — float residue
 * and the milligrams under the printed precision — read as nothing (`NEGLIGIBLE_FINE_GRAMS`).
 *
 * <p><b>Direction is not a verdict.</b> Metal leaving is what a selling day looks like, and the shop
 * that ran `out` every day is the one that made money. The caller draws an icon from this and never
 * a colour that says good or bad — the same rule `GoodsFlowDto.Net` carries on the backend, for the
 * same reason.</p>
 */
export function directionOf(pureGoldIn: number, pureGoldOut: number): SaleDirection {
  if (pureGoldIn < NEGLIGIBLE_FINE_GRAMS && pureGoldOut < NEGLIGIBLE_FINE_GRAMS) return 'cash';

  const net = pureGoldIn - pureGoldOut;

  if (net >= NEGLIGIBLE_FINE_GRAMS) return 'in';
  if (net <= -NEGLIGIBLE_FINE_GRAMS) return 'out';

  return 'even';
}

/**
 * What the card's chip says: which way the gold went, or — on a fiş that is not about gold — what
 * kind of fiş it is.
 *
 * <p><b>Direction is read off has altın, so it only means something on a gold fiş.</b> A silver
 * bracelet sold for cash carries no gold either way and read as "Para", beside a profit in has gümüş;
 * a watch read the same. The list carries no silver figures to take a direction from, so those two
 * say what they are instead.</p>
 */
export type SaleBadge = SaleDirection | 'silver' | 'fixedCost';

export function badgeOf(
  sale: Pick<SaleDocumentListItemDto, 'kind' | 'pureGoldIn' | 'pureGoldOut'>,
): SaleBadge {
  switch (sale.kind) {
    case 'Silver':
      return 'silver';
    case 'FixedCost':
      return 'fixedCost';
    case 'Gold':
      return directionOf(sale.pureGoldIn, sale.pureGoldOut);
  }
}
