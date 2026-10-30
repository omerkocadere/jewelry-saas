import type { SchemaPath } from '@angular/forms/signals';
import { atLeast, atMost } from '@shared/forms';

/**
 * The least and the most a workmanship share may be, mirroring the server's rule to the hundredth it
 * keeps (`LaborShareRules`, behind `UpdateInvoicingSettingsCommandValidator` and the fiş invoice's two
 * validators): above 0, since at 0 there is no workmanship to charge VAT on, and no more than 30 —
 * the VAT on an invoice comes out of the share, so one typed too high is VAT the tenant pays out of its
 * own pocket on every sale.
 */
const LABOR_SHARE: LaborShareRange = { least: 0.01, most: 30 };

/** The least and the most a share's box takes. */
export interface LaborShareRange {
  least: number;
  most: number;
}

/**
 * What an online order's invoice issued by hand takes (`LaborShareRules.OrderLaborShare`): 0 too —
 * it is then a plain sale, as ikas sells it, VAT on all of it — and up to 50, the owner's rule: the
 * order is in front of them as they type. Nowhere else: a fiş's special base is its workmanship, and
 * the tenant's own share runs unattended.
 */
export const ORDER_LABOR_SHARE: LaborShareRange = { least: 0, most: 50 };

/** How long an invoice's figures wait for the typed share to stop before the server is asked again. */
export const RETYPE_DEBOUNCE_MS = 400;

/**
 * Past this a share is allowed but looks like a typo: `<app-labor-share-warning>` asks the owner to
 * check it. A client-only line — the server refuses past the range's most and has no warnings.
 */
export const HIGH_LABOR_SHARE = 20;

/**
 * The bounds of a share's box, for the form it is bound to — the tenant's own share on the settings
 * page, and the one a single fiş is invoiced at.
 *
 * <p><b>The form's, and never the box's.</b> Both boxes used to carry these as `[min]` / `[max]`,
 * and PrimeNG's number box enforces a bound by moving the figure: as focus left it a typed 150
 * became the bound and a typed 0 became 0,01 — a share nobody typed, saved as the tenant's rule or
 * issued on an invoice. `atLeast` / `atMost` refuse the figure and leave it in the box; all a box is
 * told is `[min]="0"`, which keeps the minus sign out.</p>
 *
 * <p>An empty box passes: whether a share is required is each form's own to say.</p>
 *
 * @param range {@link ORDER_LABOR_SHARE} for an online order's invoice; every other box's is the
 *   default.
 */
export function laborShareBounds(
  path: SchemaPath<number | null>,
  range: LaborShareRange = LABOR_SHARE,
): void {
  atLeast(path, range.least);
  atMost(path, range.most);
}

/**
 * Whether a figure is a share an invoice can carry — {@link laborShareBounds} for a value read
 * outside its form, such as one held back until the typing stops. None typed is none refused.
 */
export function isLaborShare(share: number | null, range: LaborShareRange = LABOR_SHARE): boolean {
  return share === null || (share >= range.least && share <= range.most);
}

/**
 * Whether a share is one the server takes but that is worth a second look — over
 * {@link HIGH_LABOR_SHARE} and still within the range. A share the form refuses is told by its error,
 * and is not warned about as well.
 */
export function isHighLaborShare(
  share: number | null,
  range: LaborShareRange = LABOR_SHARE,
): boolean {
  return share !== null && share > HIGH_LABOR_SHARE && share <= range.most;
}
