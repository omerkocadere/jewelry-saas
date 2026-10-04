import type { DisplayCurrency, ValuationSide } from '@core/api/models';
import { isPricedAtPar, type ValuableRef } from '@shared/valuables/valuable';
import {
  isAtLabel,
  itemAsset,
  lineTotal,
  round,
  tenderAsset,
  tenderSettles,
  type Baskets,
  type DraftItem,
  type DraftTender,
} from './sale-draft';

/**
 * Reads the shop's own price for one unit of something, on a named rate lock.
 *
 * <p>An interface, so the rule in this file is tested without a server: the screen answers it from
 * `getProductById` and `valueValuable`, a spec from two functions.</p>
 */
export interface ShopPriceReader {
  /**
   * A barcoded piece's label — null when nothing can price the piece on that lock: the lock holds
   * no rate for what it is made of. Never a label of zero, which a renewal would offer as a price;
   * see {@link labelOfPiece}.
   */
  product(productId: number, rateLockId: string): Promise<number | null>;
  /** One unit of a valuable on the side of the counter it moves — null when nothing quotes it. */
  valuable(ref: ValuableRef, side: ValuationSide, rateLockId: string): Promise<number | null>;
}

/**
 * A barcoded piece's label, from the price the server answered for it on a lock — or null when that
 * answer is not a price.
 *
 * <p>The server prices a piece at 0 when the rate its pricing mode needs is not on the lock
 * (`ProductEnrichment.CalculatePrice`). That is "nothing quotes this piece", not a figure: read as
 * one it would put "Yeni fiyat ₺0,00" on the filled button and move the piece to nothing, and a
 * line with no label has no floor on the server to stop it being sold there. Null is the answer a
 * valuable gives in the same silence — the line keeps its price and leaves without a label.</p>
 */
export function labelOfPiece(price: number): number | null {
  return price > 0 ? price : null;
}

/** The shop's price for each line on a new lock, index for index — null where the line has none. */
export interface ShopPrices {
  readonly items: readonly (number | null)[];
  readonly tenders: readonly (number | null)[];
}

/** A line whose shop price could not be read, so the renewal it was part of did not happen. */
export class LineNotRepriced extends Error {
  constructor(
    readonly line: DraftItem | DraftTender,
    readonly reason: unknown,
  ) {
    super(`"${line.label}" could not be re-priced`);
    this.name = 'LineNotRepriced';
  }
}

/**
 * Reads every line's shop price on a new rate lock.
 *
 * <p><b>Every line, labelled or not.</b> A line added while nothing quoted it may be quoted now,
 * and then it has a label to be measured against again. Only money in the fiş's own currency is
 * skipped: its price is its face, on any lock.</p>
 *
 * <p><b>All of them, or none.</b> One line that cannot be read rejects the lot, naming the line.
 * Carrying on with the rest would seal that line at its old price on the new rate — "eski fiyat
 * kalsın", chosen for the seller, on a line they were never asked about.</p>
 */
export async function readShopPrices(
  basket: Baskets,
  currency: DisplayCurrency,
  rateLockId: string,
  reader: ShopPriceReader,
): Promise<ShopPrices> {
  const [items, tenders] = await Promise.all([
    Promise.all(
      basket.items.map((line) =>
        named(line, () => {
          if (line.productId !== null) return reader.product(line.productId, rateLockId);

          const asset = itemAsset(line);

          return asset === null || atPar(asset, currency)
            ? null
            : reader.valuable(asset, 'Sell', rateLockId);
        }),
      ),
    ),
    Promise.all(
      basket.tenders.map((line) =>
        named(line, () => {
          const asset = tenderAsset(line);

          return atPar(asset, currency) ? null : reader.valuable(asset, 'Buy', rateLockId);
        }),
      ),
    ),
  ]);

  return { items, tenders };
}

/** Asks one line's price, and puts the line's name on the failure if there is one. */
async function named(
  line: DraftItem | DraftTender,
  ask: () => Promise<number | null> | null,
): Promise<number | null> {
  try {
    return await ask();
  } catch (reason) {
    throw new LineNotRepriced(line, reason);
  }
}

function atPar(asset: ValuableRef, currency: DisplayCurrency): boolean {
  return isPricedAtPar(asset.kind, asset.currency, currency);
}

/**
 * What renewing the rate does to a basket — both answers the seller may give, worked out before
 * either is asked.
 */
export interface Renewal {
  /** Every label on the new lock, every price where it was — "eski fiyat kalsın". */
  readonly kept: Baskets;
  /** As {@link kept}, with the lines that stood at their label moved to the new one — "yeni fiyat". */
  readonly moved: Baskets;
  /**
   * What the lines at their label come to as they stand, netted the way the fiş nets them — what the
   * till gives less what it takes — and stated as a magnitude. On a sale that is the goods' total, on
   * a purchase what is paid for the metal, on a trade-in the difference.
   */
  readonly keptTotal: number;
  /** {@link keptTotal}, at the new labels. */
  readonly movedTotal: number;
  /** Whether the two totals differ — whether there is anything to ask the seller. */
  readonly changed: boolean;
}

/**
 * Works out both outcomes of a renewal from the prices read on the new lock.
 *
 * <p><b>A line at its label may move; a price somebody argued never does.</b> "At its label" is
 * {@link isAtLabel} against the label the line carried <i>before</i> — the new one is what it would
 * move to. Either way every line leaves with the new label, because a seller's floor and the next
 * renewal are both measured against it.</p>
 *
 * <p><b>Unchanged means the totals, not each line.</b> Where the lines at their label come to the
 * same money as before, they are moved without a question: what the customer pays is the same, and
 * a question with one answer is a tap spent for nothing.</p>
 */
export function renewalOf(basket: Baskets, prices: ShopPrices): Renewal {
  const items = basket.items.map((line, index) =>
    repriced(line, prices.items[index] ?? null, lineTotal),
  );
  const tenders = basket.tenders.map((line, index) =>
    repriced(line, prices.tenders[index] ?? null, tenderSettles),
  );

  const keptNet = round(
    sumOf(items, (line) => line.keptAmount) - sumOf(tenders, (line) => line.keptAmount),
  );
  const movedNet = round(
    sumOf(items, (line) => line.movedAmount) - sumOf(tenders, (line) => line.movedAmount),
  );

  return {
    kept: { items: items.map((line) => line.kept), tenders: tenders.map((line) => line.kept) },
    moved: { items: items.map((line) => line.moved), tenders: tenders.map((line) => line.moved) },
    keptTotal: Math.abs(keptNet),
    movedTotal: Math.abs(movedNet),
    changed: keptNet !== movedNet,
  };
}

/** One line, both ways, and what it counts for in the totals — nothing unless it may move. */
interface Repriced<T> {
  readonly kept: T;
  readonly moved: T;
  readonly keptAmount: number;
  readonly movedAmount: number;
}

function repriced<T extends DraftItem | DraftTender>(
  line: T,
  fresh: number | null,
  amountOf: (line: T) => number,
): Repriced<T> {
  const kept: T = { ...line, labelPrice: fresh };

  if (fresh === null || !isAtLabel(line)) {
    return { kept, moved: kept, keptAmount: 0, movedAmount: 0 };
  }

  const moved: T = { ...kept, price: fresh };

  return { kept, moved, keptAmount: amountOf(line), movedAmount: amountOf(moved) };
}

function sumOf<T>(lines: readonly T[], amountOf: (line: T) => number): number {
  return lines.reduce((total, line) => total + amountOf(line), 0);
}
