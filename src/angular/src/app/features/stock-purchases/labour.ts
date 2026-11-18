import type { SettlementUnit } from '@core/api/models';
import { isMetalUnit } from '@shared/money';
import { fromMilyem, toMilyem } from '@shared/utils/product-helpers';

/**
 * The units a line's labour may be quoted in: milyem of fine gold, or a money the tenant prices in.
 *
 * <p>Mirrors `StockPurchaseLine.IsLabourUnit`. Fine silver is out because the goods are gold, and
 * sterling because nothing quotes it — offering either would be a choice the server only refuses.</p>
 */
export type LabourUnit = Extract<SettlementUnit, 'PureGoldGram' | 'TRY' | 'USD' | 'EUR'>;

/** In the order a workshop quotes: milyem first, then the monies. */
export const LABOUR_UNITS: readonly LabourUnit[] = ['PureGoldGram', 'TRY', 'USD', 'EUR'];

/**
 * A labour figure as it is typed, turned into the rate the API takes.
 *
 * <p><b>Milyem is typed whole and travels as a fraction</b> — 40 is 0,040 g of has for every gram —
 * the way a product's işçilik does, through the same `fromMilyem`. Money is a rate per gram already
 * and goes out as typed.</p>
 */
export function labourRateOf(typed: number | null, unit: SettlementUnit): number | null {
  return isMetalUnit(unit) ? fromMilyem(typed) : typed;
}

/** {@link labourRateOf} read backwards: a stored rate as the figure that was typed for it. */
export function typedLabourOf(rate: number, unit: SettlementUnit): number {
  return isMetalUnit(unit) ? (toMilyem(rate) ?? 0) : rate;
}
