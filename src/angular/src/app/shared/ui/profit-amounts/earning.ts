import type { ProfitAmountDto, SaleDocumentStatus } from '@core/api/models';

/**
 * What a screen may say about a fiş's profit.
 *
 * <p><b>Four states, and the payload names all four.</b> A reader who may not see earnings gets
 * `isProfitUncomputed: null` — withheld is its own value, never `false` — and the screen prints no
 * profit and no placeholder for one. A cancelled fiş earned nothing: the document keeps what it once
 * stored, but the reports count completed fişler only, so no screen prints it either — the "İptal"
 * tag already says why. A fiş with a leg nobody could value says so rather than printing a partial
 * figure. Everything else carries one figure per unit, for `ProfitAmounts` to print.</p>
 *
 * <p><b>Read off the payload, never the role</b>, so the screen cannot disagree with what arrived:
 * `EarningsConfidentiality` decides on the server, and hiding a figure here is only an honest UI.</p>
 */
export type SaleEarning =
  | { readonly state: 'withheld' }
  | { readonly state: 'cancelled' }
  | { readonly state: 'uncomputed' }
  | { readonly state: 'computed'; readonly profits: readonly ProfitAmountDto[] };

/** The two states a screen draws a profit block for — a figure, or the word that there is none. */
export type ShownEarning = Extract<SaleEarning, { state: 'computed' | 'uncomputed' }>;

/**
 * The profit fields a drawer's history carries on every transaction.
 *
 * <p>`profits` is nullable because only a fiş earns: a transfer arrives with both profit fields
 * null, and reads as withheld — nothing to print. `isCancelled` is the transaction's own; on a
 * transfer it means the value went back, and changes nothing here.</p>
 */
export interface EarningFields {
  readonly isCancelled: boolean;
  readonly isProfitUncomputed: boolean | null;
  readonly profits: readonly ProfitAmountDto[] | null;
}

/** The profit fields of a fiş as the fiş screens receive it — the list row and the document. */
export interface DocumentEarningFields {
  readonly status: SaleDocumentStatus;
  readonly isProfitUncomputed: boolean | null;
  readonly profits: readonly ProfitAmountDto[];
}

/**
 * See {@link SaleEarning}.
 *
 * <p><b>Withheld is read first.</b> A reader who may not see earnings learns nothing about them,
 * cancelled or not; the cancellation is on the tag they can already read.</p>
 */
export function readEarning(fields: EarningFields): SaleEarning {
  if (fields.isProfitUncomputed === null) return { state: 'withheld' };
  if (fields.isCancelled) return { state: 'cancelled' };
  if (fields.isProfitUncomputed) return { state: 'uncomputed' };

  return { state: 'computed', profits: fields.profits ?? [] };
}

/** {@link readEarning} for a fiş, which says it was cancelled by its status. */
export function readDocumentEarning(document: DocumentEarningFields): SaleEarning {
  return readEarning({
    isCancelled: document.status === 'Cancelled',
    isProfitUncomputed: document.isProfitUncomputed,
    profits: document.profits,
  });
}

/** The earning when a screen draws a block for it; null when it prints nothing at all. */
export function shownEarning(earning: SaleEarning): ShownEarning | null {
  return earning.state === 'computed' || earning.state === 'uncomputed' ? earning : null;
}
