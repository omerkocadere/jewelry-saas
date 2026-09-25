import type { ProfitAmountDto, SaleDocumentStatus } from '@core/api/models';

/**
 * What a screen prints about a fiş's profit: a figure per unit, or the word that there is none.
 *
 * <p><b>Four states arrive, and two of them are drawn.</b> A reader who may not see earnings gets
 * `isProfitUncomputed: null` — withheld is its own value, never `false` — and the screen prints no
 * profit and no placeholder for one. A cancelled fiş earned nothing: the document keeps what it once
 * stored, but the reports count completed fişler only, so no screen prints it either — the "İptal"
 * tag already says why. Both of those read as <code>null</code>: every screen draws them the same way,
 * which is not at all. A fiş with a leg nobody could value says so rather than printing a partial
 * figure. Everything else carries one figure per unit, for `ProfitAmounts` to print.</p>
 *
 * <p><b>Read off the payload, never the role</b>, so the screen cannot disagree with what arrived:
 * `EarningsConfidentiality` decides on the server, and hiding a figure here is only an honest UI.</p>
 */
export type ShownEarning =
  | { readonly state: 'uncomputed' }
  | { readonly state: 'computed'; readonly profits: readonly ProfitAmountDto[] };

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
 * The profit block a fiş prints, or null when it prints none — see {@link ShownEarning}.
 *
 * <p><b>Withheld is read first.</b> A reader who may not see earnings learns nothing about them,
 * cancelled or not; the cancellation is on the tag they can already read.</p>
 */
export function readEarning(fields: EarningFields): ShownEarning | null {
  if (fields.isProfitUncomputed === null || fields.isCancelled) return null;
  if (fields.isProfitUncomputed) return { state: 'uncomputed' };

  return { state: 'computed', profits: fields.profits ?? [] };
}

/** {@link readEarning} for a fiş, which says it was cancelled by its status. */
export function readDocumentEarning(document: DocumentEarningFields): ShownEarning | null {
  return readEarning({
    isCancelled: document.status === 'Cancelled',
    isProfitUncomputed: document.isProfitUncomputed,
    profits: document.profits,
  });
}
