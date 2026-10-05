import type { BillingCycle, SubscriptionDetailDto } from '@core/api/models';

/**
 * What a subscription payment may be, and what one of a given size comes to: the bounds the payment
 * form refuses by, the total a number of periods costs, and the period it would open.
 *
 * Here rather than on `SubscriptionView` for the reason `correction.ts` sits beside the vault dialog:
 * every branch below decides what an admin is shown beside the "Ödeme Kaydet" button, and a spec pins
 * that without rendering the screen.
 *
 * <p><b>Why every reader asks whether the figure is one a payment can have.</b> The form's boxes
 * refuse a figure outside their bounds and leave it as typed. They used to move it to the bound
 * instead, and what read them leaned on that without saying so: a count was never under 1 once the
 * box was left, and `?? 1` stood in for an empty one. Read as typed, a 0 projected a period ending
 * the day before it began at a monthly average of 0 ÷ 0, and a 99 all ninety-nine months of one,
 * drawn as if valid beside "en fazla 36". A payment the form refuses opens no period and has no
 * price: both answers below are then none.</p>
 */

/** The fewest periods a payment opens, and the least it may be for. The form's bounds, said once. */
export const MIN_PERIOD_COUNT = 1;
export const MIN_PAYMENT_AMOUNT = 1;

/** The most periods one payment may open: three years, in months or in years. */
export function maxPeriodCountOf(billingCycle: BillingCycle | undefined): number {
  return billingCycle === 'Yearly' ? 3 : 36;
}

/** The subscription's own terms a payment is figured on. */
type PaymentTerms = Pick<
  SubscriptionDetailDto,
  'billingCycle' | 'nextPeriodStartDate' | 'standardPeriodAmount'
>;

/** The period a payment would open, and what it comes to a month. */
export interface PeriodProjection {
  readonly periodCount: number;
  readonly startDate: Date;
  /** The last day paid for — the period is inclusive. */
  readonly newEndDate: Date;
  /** The payment spread over the months it covers, to the cent. */
  readonly perMonth: number;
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
 * What `periodCount` periods cost at the server's own per-period price (flat and yearly discounts
 * already applied) — or null for a count no payment can have. The discount math lives only on the
 * server, so this can't drift from `RecordPaymentCommand`.
 */
export function periodAmount(periodCount: number | null, terms: PaymentTerms): number | null {
  return isPeriodCount(periodCount, terms.billingCycle)
    ? terms.standardPeriodAmount * periodCount
    : null;
}

/**
 * The period a payment of `amount` for `periodCount` periods would open — or null where the two
 * boxes hold no payment that could be recorded: a count of 0 or past the most, an amount under the
 * least, either box empty.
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
  if (amount === null || amount < MIN_PAYMENT_AMOUNT) return null;

  const months = periodCount * (terms.billingCycle === 'Monthly' ? 1 : 12);

  // Parse the DateOnly string ("yyyy-MM-dd") as LOCAL midnight, matching how DatePipe renders bare
  // date strings. `new Date("2026-07-21")` would parse as UTC and display a day early in UTC− zones.
  const [year, month, day] = terms.nextPeriodStartDate.split('-').map(Number);
  const startDate = new Date(year, month - 1, day);

  const newEndDate = new Date(startDate);
  newEndDate.setMonth(newEndDate.getMonth() + months);
  // Subtract 1 day to get period end (period is inclusive)
  newEndDate.setDate(newEndDate.getDate() - 1);

  return { periodCount, startDate, newEndDate, perMonth: Number((amount / months).toFixed(2)) };
}
