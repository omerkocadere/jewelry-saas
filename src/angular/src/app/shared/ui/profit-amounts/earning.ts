import type { ProfitAmountDto } from '@core/api/models';

/**
 * What a screen may say about a fiş's profit.
 *
 * <p><b>Three states, and the server names all three.</b> A reader who may not see earnings gets
 * `isProfitUncomputed: null` — withheld is its own value, never `false` — and the screen prints no
 * profit and no placeholder for one. A fiş with a leg nobody could value says so rather than printing
 * a partial figure. Everything else carries one figure per unit, for `ProfitAmounts` to print.</p>
 *
 * <p><b>Read off the payload, never the role</b>, so the screen cannot disagree with what arrived:
 * `EarningsConfidentiality` decides on the server, and hiding a figure here is only an honest UI.</p>
 */
export type SaleEarning =
  | { readonly state: 'withheld' }
  | { readonly state: 'uncomputed' }
  | { readonly state: 'computed'; readonly profits: readonly ProfitAmountDto[] };

/**
 * The profit fields every fiş-shaped payload carries.
 *
 * <p>`profits` is nullable because a drawer's history carries them on every transaction and only a
 * fiş earns: a transfer arrives with both fields null, and reads as withheld — nothing to print.</p>
 */
export interface EarningFields {
  readonly isProfitUncomputed: boolean | null;
  readonly profits: readonly ProfitAmountDto[] | null;
}

/** See {@link SaleEarning}. */
export function readEarning(fields: EarningFields): SaleEarning {
  if (fields.isProfitUncomputed === null) return { state: 'withheld' };
  if (fields.isProfitUncomputed) return { state: 'uncomputed' };

  return { state: 'computed', profits: fields.profits ?? [] };
}
