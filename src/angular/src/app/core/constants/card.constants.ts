/**
 * The longest instalment run the fiş accepts — mirrors `SaleTenderCardTerms.MaxInstalments`.
 *
 * Offering more on the commission sheet would put a run in front of the counter that
 * `CompleteSaleDocumentCommandValidator` then refuses, which the seller finds out with a customer
 * already waiting. The domain constant is authoritative; change it there first.
 */
export const MAX_INSTALMENTS = 36;

/**
 * The largest commission rate either card screen accepts, in percent.
 *
 * <p>Mirrors `SaleTenderCardTerms.CommissionRateCeiling`, which is <b>exclusive</b>: 100% leaves the
 * tenant nothing, and on a customer-borne line it has no answer at all, because no charge is large
 * enough to cover it. Both screens' bounds are inclusive — the sheet's refusal of a row over it, the
 * tender dialog's `atMost` — and these fields carry two decimals, so the largest rate either takes
 * is one hundredth short of the ceiling.</p>
 *
 * <p>One name because the two screens disagreed — the sheet capped at 99,99 and the tender dialog at
 * 100 — so a rate the sheet refused to store was still typeable straight onto a sale line.</p>
 */
export const MAX_COMMISSION_RATE = 99.99;
