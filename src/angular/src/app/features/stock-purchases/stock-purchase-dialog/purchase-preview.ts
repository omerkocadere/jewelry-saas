import type { Karat, SettlementUnit, StockPurchaseDebtDto } from '@core/api/models';
import { isMetalUnit } from '@shared/money';
import { getKaratFinenessMark } from '@shared/utils/product-helpers';
import type { LabourUnit } from '../labour';

/** One line as the API takes it — a weight at a hallmark, and the labour rate it was bought at. */
export interface PreviewLine {
  readonly purity: Karat | null;
  readonly grams: number | null;
  /** Labour for one gram: a fraction when quoted in milyem (0,040), money a gram otherwise. */
  readonly labourRate: number | null;
  readonly labourUnit: LabourUnit;
}

/** What the lines typed so far come to. */
export interface PurchasePreview {
  /** The weight taken in, across every line that has one. */
  readonly grams: number;
  /** The fine gold in those goods, before any labour — to the milligram, as the lines keep it. */
  readonly fineGrams: number;
  /** What the purchase owes, one figure per register: fine gold first, then each money. */
  readonly debts: readonly StockPurchaseDebtDto[];
}

/** The order the server lists the monies in: `SettlementUnit`'s own. */
const MONEY_ORDER: readonly SettlementUnit[] = ['TRY', 'USD', 'EUR', 'GBP'];

/**
 * A typed figure as a whole number of its smallest step — hundredths of a gram, ten-thousandths of
 * a rate. `Math.round` only takes the binary noise off: 1,15 × 100 is 114,99999999999999.
 */
function steps(value: number, decimals: number): bigint {
  return BigInt(Math.round(value * 10 ** decimals));
}

/** `amount / divisor`, halves away from zero — `MidpointRounding.AwayFromZero`. */
function divideRounded(amount: bigint, divisor: bigint): bigint {
  const half = divisor / 2n;

  return amount < 0n ? -((-amount + half) / divisor) : (amount + half) / divisor;
}

/**
 * What a purchase of these lines would owe — the server's own arithmetic, for the summary under
 * the lines. A preview and nothing more: none of it is sent, and the server works it out again.
 *
 * <p><b>The same rounding in the same places</b> (`StockPurchaseLine.Create`, `StockPurchaseDebt.Of`):
 * a line's fine gold and its milyem labour to the milligram, its money labour to the kuruş, then the
 * has of every line as one figure and each money as its own, at the ledger's two decimals.</p>
 *
 * <p><b>In whole numbers, not in floating point.</b> A weight times a hallmark lands on an exact
 * half all the time — 7,50 g of 14 ayar is 4,3875 g of has, and one 14 ayar weight in twenty ends
 * that way — and that is the one place a `double` cannot be trusted: its 7,5 × 0,585 is
 * 4,387499999999999, which rounds down where the server's `decimal` rounds up. Measured over every
 * weight to 100 g, two in five of those halves came out a milligram short. Every figure here was
 * typed to a known number of places, so it is counted in those steps instead and the products are
 * exact.</p>
 *
 * <p>A line with no hallmark or no weight yet is not counted: it is still being typed. One with no
 * labour typed counts its metal alone.</p>
 */
export function previewPurchase(lines: readonly PreviewLine[]): PurchasePreview {
  let hundredthGrams = 0n;
  let fineMilligrams = 0n;
  let labourMilligrams = 0n;
  const cents = new Map<SettlementUnit, bigint>();

  for (const { purity, grams, labourRate, labourUnit } of lines) {
    if (purity === null || grams === null || !(grams > 0)) continue;

    const weight = steps(grams, 2);

    hundredthGrams += weight;
    // Hundredths of a gram × milyem is 10⁻⁵ g; a hundred of those to the milligram.
    fineMilligrams += divideRounded(weight * BigInt(getKaratFinenessMark(purity)), 100n);

    if (labourRate === null) continue;

    if (isMetalUnit(labourUnit)) {
      labourMilligrams += divideRounded(weight * steps(labourRate, 3), 100n);
    } else {
      // Hundredths of a gram × ten-thousandths of a money is 10⁻⁶; ten thousand of those to the kuruş.
      const labour = divideRounded(weight * steps(labourRate, 4), 10_000n);

      cents.set(labourUnit, (cents.get(labourUnit) ?? 0n) + labour);
    }
  }

  const debts = [
    {
      unit: 'PureGoldGram' as SettlementUnit,
      cents: divideRounded(fineMilligrams + labourMilligrams, 10n),
    },
    ...MONEY_ORDER.map((unit) => ({ unit, cents: cents.get(unit) ?? 0n })),
  ]
    // A register nothing is owed in is not a debt of zero — the ledger holds no such entry.
    .filter((debt) => debt.cents > 0n)
    .map((debt) => ({ unit: debt.unit, amount: Number(debt.cents) / 100 }));

  return {
    grams: Number(hundredthGrams) / 100,
    fineGrams: Number(fineMilligrams) / 1000,
    debts,
  };
}
