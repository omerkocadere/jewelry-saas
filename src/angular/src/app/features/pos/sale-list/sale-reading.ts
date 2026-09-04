/**
 * Which way a fiş went, and by how much metal.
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

export interface SaleReading {
  readonly direction: SaleDirection;

  /** <c>in − out</c>, in grams of fine metal. Zero unless the direction is `in` or `out`. */
  readonly net: number;
}

/**
 * Half a milligram — under the third decimal the ledger stores, so anything smaller is float noise.
 *
 * <p>Both figures arrive rounded to three places, so a true swap subtracts to exactly zero in
 * decimal and to something like 1e-16 in a double. Without this floor that residue reads as a
 * direction, and the card prints "+0,000 Has" — a gain of none, where the honest answer is a swap.</p>
 */
const HALF_A_MILLIGRAM = 0.0005;

/**
 * <b>Direction is not a verdict.</b> Metal leaving is what a selling day looks like, and the shop
 * that ran `out` every day is the one that made money. The caller draws an icon and a signed number
 * from this and never a colour that says good or bad — the same rule `GoodsFlowDto.NetPureGold`
 * carries on the backend, for the same reason.
 */
export function readSale(pureGoldIn: number, pureGoldOut: number): SaleReading {
  if (pureGoldIn < HALF_A_MILLIGRAM && pureGoldOut < HALF_A_MILLIGRAM) {
    return { direction: 'cash', net: 0 };
  }

  const net = pureGoldIn - pureGoldOut;

  if (net >= HALF_A_MILLIGRAM) return { direction: 'in', net };
  if (net <= -HALF_A_MILLIGRAM) return { direction: 'out', net };

  return { direction: 'even', net: 0 };
}
