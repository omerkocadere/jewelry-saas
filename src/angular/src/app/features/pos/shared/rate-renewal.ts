import type { DisplayCurrency, ValuationSide } from '@core/api/models';
import { isPricedAtPar, isSameValuable, type ValuableRef } from '@shared/valuables/valuable';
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
 * Reads the tenant's own price for one unit of something, on a named rate lock.
 *
 * <p>An interface, so the rule in this file is tested without a server: the screen answers it from
 * `getProductById` and `valueValuable`, a spec from two functions.</p>
 */
export interface TenantPriceReader {
  /**
   * A barcoded piece's label — null when nothing can price the piece on that lock: the lock holds
   * no rate for what it is made of. The server says that as no price, and it is handed on as said:
   * a zero is a price, which a renewal would offer as one.
   */
  product(productId: number, rateLockId: string): Promise<number | null>;
  /** One unit of a valuable on the side of the counter it moves — null when nothing quotes it. */
  valuable(ref: ValuableRef, side: ValuationSide, rateLockId: string): Promise<number | null>;
}

/** The tenant's price for each line on a new lock, index for index — null where the line has none. */
export interface TenantPrices {
  readonly items: readonly (number | null)[];
  readonly tenders: readonly (number | null)[];
}

/** A line whose tenant price could not be read, so the renewal it was part of did not happen. */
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
 * Reads every line's tenant price on a new rate lock.
 *
 * <p><b>Every line, labelled or not.</b> A line added while nothing quoted it may be quoted now,
 * and then it has a label to be measured against again. Only money in the fiş's own currency is
 * skipped: its price is its face, on any lock.</p>
 *
 * <p><b>All of them, or none.</b> One line that cannot be read rejects the lot, naming the line.
 * Carrying on with the rest would seal that line at its old price on the new rate — "eski fiyat
 * kalsın", chosen for the seller, on a line they were never asked about.</p>
 *
 * <p><b>One question is asked once.</b> Two lines of one valuable on one side of the counter — a
 * çeyrek per piece beside a lot of them, hurda at two agreed prices — are the same question on
 * the same lock, and on a lock every answer to it is the same figure. Both read the one answer,
 * so a basket of four hurda rows is one request and not four. What the tenant sells a thing for and
 * what it pays for it are two questions, and a barcoded piece is its own: one row is one piece.</p>
 */
export async function readTenantPrices(
  basket: Baskets,
  currency: DisplayCurrency,
  rateLockId: string,
  reader: TenantPriceReader,
): Promise<TenantPrices> {
  const valuable = onceEach(reader, rateLockId);

  const [items, tenders] = await Promise.all([
    Promise.all(
      basket.items.map((line) =>
        named(line, () => {
          if (line.productId !== null) return reader.product(line.productId, rateLockId);

          const asset = itemAsset(line);

          return asset === null || atPar(asset, currency) ? null : valuable(asset, 'Sell');
        }),
      ),
    ),
    Promise.all(
      basket.tenders.map((line) =>
        named(line, () => {
          const asset = tenderAsset(line);

          return atPar(asset, currency) ? null : valuable(asset, 'Buy');
        }),
      ),
    ),
  ]);

  return { items, tenders };
}

/**
 * `reader.valuable` on one lock, asking each question once: the first line that wants a valuable
 * on a side sends the request, and every later one is handed the same answer — or the same
 * failure, which each line then puts its own name on.
 *
 * <p>For one renewal and no longer: the answers are a lock's, and the next renewal reads on
 * another. Told apart by {@link isSameValuable} and not by a key spelled here, for the reason that
 * function gives.</p>
 */
function onceEach(
  reader: TenantPriceReader,
  rateLockId: string,
): (ref: ValuableRef, side: ValuationSide) => Promise<number | null> {
  const asked: { ref: ValuableRef; side: ValuationSide; answer: Promise<number | null> }[] = [];

  return (ref, side) => {
    const before = asked.find((ask) => ask.side === side && isSameValuable(ask.ref, ref));
    if (before) return before.answer;

    const answer = reader.valuable(ref, side, rateLockId);
    asked.push({ ref, side, answer });

    return answer;
  };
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
  /**
   * {@link keptTotal}, at the new labels — <b>stated in the direction the old figure runs</b>.
   *
   * <p>A magnitude, then, whenever the money still runs the way it did, which is nearly always. On a
   * trade-in close to even the two sides can cross: the customer was to pay ₺10 and now the tenant pays
   * ₺15. That is −15 here, and the button prints the sign, because two bare figures — "Yeni fiyat
   * ₺15,00", "Eski fiyat ₺10,00 kalsın" — read as the same payment grown by five.</p>
   *
   * <p>An old figure of nought runs neither way, so the new one beside it is a magnitude.</p>
   */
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
export function renewalOf(basket: Baskets, prices: TenantPrices): Renewal {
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
    movedTotal: inDirectionOf(keptNet, movedNet),
    changed: keptNet !== movedNet,
  };
}

/**
 * `net`, stated in the direction `reference` runs: its magnitude where the two run the same way —
 * or where either is nought and runs neither — and under zero where they run against each other.
 */
function inDirectionOf(reference: number, net: number): number {
  const opposed = reference !== 0 && net !== 0 && Math.sign(net) !== Math.sign(reference);

  return opposed ? -Math.abs(net) : Math.abs(net);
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
