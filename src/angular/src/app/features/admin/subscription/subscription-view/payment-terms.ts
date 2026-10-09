import type { BillingCycle, SubscriptionDetailDto } from '@core/api/models';

/**
 * What a subscription payment may be, and what one of a given size comes to: the bounds the payment
 * form refuses by, and the period it would open.
 *
 * Here rather than on `SubscriptionView` for the reason `correction.ts` sits beside the vault dialog:
 * every branch below decides what an admin is shown beside the "Ödeme Kaydet" button, and a spec pins
 * that without rendering the screen.
 *
 * <p><b>The amount is the admin's to say.</b> Every shop is on a price of its own, so nothing here
 * computes what a period costs: the form takes the amount collected as typed, the server records it,
 * and a shop that pays nothing is a period at 0 — typed, like any other figure.</p>
 *
 * <p><b>Why every reader asks whether the figure is one a payment can have.</b> The form's boxes
 * refuse a figure outside their bounds and leave it as typed. They used to move it to the bound
 * instead, and what read them leaned on that without saying so: a count was never under 1 once the
 * box was left, and `?? 1` stood in for an empty one. Read as typed, a 0 projected a period ending
 * the day before it began at a monthly average of 0 ÷ 0, and a 99 all ninety-nine months of one,
 * drawn as if valid beside "en fazla 36". A payment the form refuses opens no period.</p>
 */

/** The fewest periods a payment opens. */
export const MIN_PERIOD_COUNT = 1;

/**
 * The least a payment may be for. A period may be opened at nothing — a shop that pays nothing; a
 * supplementary payment is money added to a period already open, and nothing is not a payment.
 */
export function leastAmountOf(isSupplementary: boolean): number {
  return isSupplementary ? 1 : 0;
}

/** The most periods one payment may open: three years, in months or in years. */
export function maxPeriodCountOf(billingCycle: BillingCycle | undefined): number {
  return billingCycle === 'Yearly' ? 3 : 36;
}

/** The subscription's own terms a period is figured on. */
type PaymentTerms = Pick<SubscriptionDetailDto, 'billingCycle' | 'nextPeriodStartDate'>;

/** The period a payment would open, and what it comes to a month. */
export interface PeriodProjection {
  readonly periodCount: number;
  readonly startDate: Date;
  /** The last day paid for — the period is inclusive. */
  readonly newEndDate: Date;
  /** The amount spread over the months it covers, to the cent — or null while no amount is typed. */
  readonly perMonth: number | null;
}

/** A number of periods a payment on this cycle can open. An empty box is none. */
function isPeriodCount(
  periodCount: number | null,
  billingCycle: BillingCycle,
): periodCount is number {
  return (
    periodCount !== null &&
    periodCount >= MIN_PERIOD_COUNT &&
    periodCount <= maxPeriodCountOf(billingCycle)
  );
}

/**
 * The period a payment for `periodCount` periods would open — or null where the box holds no count a
 * payment can have: 0, past the most, or empty. The dates do not wait for the amount: how long is
 * known as soon as the count is, and the monthly figure joins it once an amount is typed.
 *
 * <p>The start date and the fresh-start flag are the server's (single source of truth with
 * `RecordPaymentCommand`); this only projects the end date forward by the count.</p>
 */
export function periodProjection(
  payment: { readonly periodCount: number | null; readonly amount: number | null },
  terms: PaymentTerms,
): PeriodProjection | null {
  const { periodCount, amount } = payment;
  if (!isPeriodCount(periodCount, terms.billingCycle)) return null;

  const months = periodCount * (terms.billingCycle === 'Monthly' ? 1 : 12);

  // Parse the DateOnly string ("yyyy-MM-dd") as LOCAL midnight, matching how DatePipe renders bare
  // date strings. `new Date("2026-07-21")` would parse as UTC and display a day early in UTC− zones.
  const [year, month, day] = terms.nextPeriodStartDate.split('-').map(Number);
  const startDate = new Date(year, month - 1, day);

  const newEndDate = new Date(startDate);
  newEndDate.setMonth(newEndDate.getMonth() + months);
  // Subtract 1 day to get period end (period is inclusive)
  newEndDate.setDate(newEndDate.getDate() - 1);

  const perMonth = amount === null || amount < 0 ? null : Number((amount / months).toFixed(2));

  return { periodCount, startDate, newEndDate, perMonth };
}
