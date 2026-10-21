import type { TrackedOrderListItemDto, UpdateTrackedOrderTermsCommand } from '@core/api/models';

/** One or two of the five things the shop decides about an order. */
export type OrderTermsChange = Partial<Omit<UpdateTrackedOrderTermsCommand, 'id'>>;

/**
 * The shop's decisions about an order — its kind, the ship-after day, urgency, its two notes — go to the
 * server as one body. The controls that edit them live apart, so each lays its own change over what the
 * order holds now and leaves the rest as it is.
 */
export function termsBody(
  order: TrackedOrderListItemDto,
  change: OrderTermsChange,
): UpdateTrackedOrderTermsCommand {
  return {
    id: order.id,
    kind: order.kind,
    specialShipDate: order.specialShipDate,
    isUrgent: order.isUrgent,
    note: order.note,
    paymentNote: order.paymentNote,
    ...change,
  };
}
