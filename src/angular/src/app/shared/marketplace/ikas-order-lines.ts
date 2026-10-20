import type { IkasOrderLineDto } from '@core/api/models';

/**
 * What a line charges before the order-level discounts, shipping and interest: the unit price the customer
 * was offered — the discounted one where there is one — times the pieces.
 *
 * <p><b>Never ikas's `finalPrice`</b> — the DTO leaves it out. ikas spreads the order's adjustments across its
 * lines, so that figure is the line's share of the final total: showing it and then the adjustments below
 * counts every discount twice.
 * The lines add up to ikas's own `totalPrice`, and the adjustments take that to `totalFinalPrice` — checked
 * against live orders.</p>
 *
 * <p>The prices are read as per piece, as ikas copies them from the variant. No live order had more than one
 * piece on a line to confirm it.</p>
 */
export function lineAmount(line: IkasOrderLineDto): number {
  return (line.salePrice ?? line.listPrice) * line.quantity;
}
