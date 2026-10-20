import type { SchemaPath } from '@angular/forms/signals';
import { atLeast, atMost } from '@shared/forms';

/**
 * The least and the most a workmanship share may be, mirroring the server's rule to the hundredth it
 * keeps (`LaborShareRules`, behind `UpdateInvoicingSettingsCommandValidator` and the fiş invoice's two
 * validators): above 0, since at 0 there is no workmanship to charge VAT on, and no more than 30 —
 * the VAT on an invoice comes out of the share, so one typed too high is VAT the shop pays out of its
 * own pocket on every sale.
 */
const MIN_LABOR_SHARE = 0.01;
const MAX_LABOR_SHARE = 30;

/**
 * Past this a share is allowed but looks like a typo: `<app-labor-share-warning>` asks the owner to
 * check it. A client-only line — the server refuses at {@link MAX_LABOR_SHARE} and has no warnings.
 */
export const HIGH_LABOR_SHARE = 20;

/**
 * The bounds of a share's box, for the form it is bound to — the shop's own share on the settings
 * page, and the one a single fiş is invoiced at.
 *
 * <p><b>The form's, and never the box's.</b> Both boxes used to carry these as `[min]` / `[max]`,
 * and PrimeNG's number box enforces a bound by moving the figure: as focus left it a typed 150
 * became the bound and a typed 0 became 0,01 — a share nobody typed, saved as the shop's rule or
 * issued on an invoice. `atLeast` / `atMost` refuse the figure and leave it in the box; all a box is
 * told is `[min]="0"`, which keeps the minus sign out.</p>
 *
 * <p>An empty box passes: whether a share is required is each form's own to say.</p>
 *
 * @param noughtAllowed An online order's invoice issued by hand takes 0 too — it then has no
 *   workmanship line, the whole order being exempt gold (`LaborShareRules.OrderLaborShare`). Nowhere
 *   else: a fiş's special base is its workmanship, and the shop's own share runs unattended.
 */
export function laborShareBounds(path: SchemaPath<number | null>, noughtAllowed = false): void {
  atLeast(path, noughtAllowed ? 0 : MIN_LABOR_SHARE);
  atMost(path, MAX_LABOR_SHARE);
}

/**
 * Whether a figure is a share an invoice can carry — {@link laborShareBounds} for a value read
 * outside its form, such as one held back until the typing stops. None typed is none refused.
 */
export function isLaborShare(share: number | null, noughtAllowed = false): boolean {
  const least = noughtAllowed ? 0 : MIN_LABOR_SHARE;
  return share === null || (share >= least && share <= MAX_LABOR_SHARE);
}

/**
 * Whether a share is one the server takes but that is worth a second look — over
 * {@link HIGH_LABOR_SHARE} and still within the bound. A share the form refuses is told by its error,
 * and is not warned about as well.
 */
export function isHighLaborShare(share: number | null): boolean {
  return share !== null && share > HIGH_LABOR_SHARE && share <= MAX_LABOR_SHARE;
}
