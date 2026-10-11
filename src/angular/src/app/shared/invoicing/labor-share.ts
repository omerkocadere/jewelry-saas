import type { SchemaPath } from '@angular/forms/signals';
import { atLeast, atMost } from '@shared/forms';

/**
 * The least and the most a workmanship share may be, mirroring the server's
 * `ExclusiveBetween(0, 100)` to the hundredth it keeps (`SaleInvoiceTermRules.LaborShare`,
 * `UpdateInvoicingSettingsCommandValidator`): at 0 there is no workmanship to charge VAT on, at 100
 * no metal.
 */
const MIN_LABOR_SHARE = 0.01;
const MAX_LABOR_SHARE = 99.99;

/**
 * The bounds of a share's box, for the form it is bound to — the shop's own share on the settings
 * page, and the one a single fiş is invoiced at.
 *
 * <p><b>The form's, and never the box's.</b> Both boxes used to carry these as `[min]` / `[max]`,
 * and PrimeNG's number box enforces a bound by moving the figure: as focus left it a typed 150
 * became 99,99 and a typed 0 became 0,01 — a share nobody typed, saved as the shop's rule or issued
 * on an invoice. `atLeast` / `atMost` refuse the figure and leave it in the box; all a box is told
 * is `[min]="0"`, which keeps the minus sign out.</p>
 *
 * <p>An empty box passes: whether a share is required is each form's own to say.</p>
 */
export function laborShareBounds(path: SchemaPath<number | null>): void {
  atLeast(path, MIN_LABOR_SHARE);
  atMost(path, MAX_LABOR_SHARE);
}

/**
 * Whether a figure is a share an invoice can carry — {@link laborShareBounds} for a value read
 * outside its form, such as one held back until the typing stops. None typed is none refused.
 */
export function isLaborShare(share: number | null): boolean {
  return share === null || (share >= MIN_LABOR_SHARE && share <= MAX_LABOR_SHARE);
}
