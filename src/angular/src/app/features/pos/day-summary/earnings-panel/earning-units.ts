import type { ProfitRankRowDto, ProfitUnitTotalDto, SettlementUnit } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import { compareEarningUnits, currencySymbol, isMetalUnit } from '@shared/money';
import type { StatAccent } from '@shared/ui';

/**
 * A period's earnings, one unit at a time.
 *
 * <p><b>Units are never added.</b> Gold fişler earn has altın, silver ones has gümüş, and a watch earns
 * the currency it was bought in. So the day's answer is one tile per unit, and a ranking is a ranking
 * <i>in</i> a unit: "who earned the most gold" and "who earned the most euros" are two questions, and
 * a list that ordered sellers by a sum of the two would be ordering by a number with no unit.</p>
 */

/** One figure on the panel's tile row. */
export interface EarningTile {
  readonly unit: SettlementUnit;
  readonly amount: number;
  /** The fişler that earned in this unit — not every fiş of the period. */
  readonly documentCount: number;
  /** A loss is the one thing on the row that needs acting on; a nought is no verdict at all. */
  readonly color: StatAccent;
}

/** The period's totals as tiles, metals first. */
export function earningTiles(profits: readonly ProfitUnitTotalDto[]): EarningTile[] {
  return [...profits]
    .sort((a, b) => compareEarningUnits(a.unit, b.unit))
    .map(({ unit, amount, documentCount }) => ({
      unit,
      amount,
      documentCount,
      color: accentOf(amount),
    }));
}

function accentOf(amount: number): StatAccent {
  if (amount < 0) return 'error';

  return amount > 0 ? 'success' : 'neutral';
}

/**
 * What a unit is called on a tile and on the ranking toggle — "Altın", "Gümüş", "€".
 *
 * <p>A currency by its symbol, which every locale prints the same way and which is what a jeweler
 * says out loud: "euro kârı" is written "€ kârı" on the till's own receipts.</p>
 */
export function unitName(unit: SettlementUnit, t: TranslateFn): string {
  return isMetalUnit(unit) ? t(`reports.profit.unit.${unit}`) : currencySymbol(unit);
}

/** One line of a ranking: who, what they earned in the unit being ranked, and on how many fişler. */
export interface RankedRow {
  readonly row: ProfitRankRowDto;
  readonly amount: number;
  /** The fişler behind {@link amount} — never the row's fişler in other units. */
  readonly documentCount: number;
}

/**
 * The rows that earned in `unit`, most first; of two equal earners, the one with more fişler in that
 * unit first.
 *
 * <p>A seller who sold only watches is not on the gold ranking at all, rather than at the bottom of
 * it with a nought they never earned.</p>
 */
export function rankByUnit(rows: readonly ProfitRankRowDto[], unit: SettlementUnit): RankedRow[] {
  return rows
    .flatMap((row) => {
      const earned = row.profits.find((profit) => profit.unit === unit);

      return earned === undefined
        ? []
        : [{ row, amount: earned.amount, documentCount: earned.documentCount }];
    })
    .sort((a, b) => b.amount - a.amount || b.documentCount - a.documentCount);
}
