import type { TranslateFn } from '@core/i18n';
import type { TagSeverity } from 'primeng/types/tag';

/**
 * ikas's own words for an order, in the reader's language.
 *
 * <p><b>The server passes ikas's enum values through as strings</b>, so a value ikas adds tomorrow
 * reaches this screen untranslated rather than breaking the payload. Each group below is therefore a
 * map of the values this release knows, and anything else is shown exactly as ikas spells it —
 * readable enough to act on, and never a blank tag.</p>
 */

/** A parcel's state, coloured by what it asks of the shop: amber is work waiting, red went wrong. */
const PACKAGE_STATUS: Record<string, TagSeverity> = {
  UNFULFILLED: 'warn',
  READY_FOR_SHIPMENT: 'info',
  PARTIALLY_READY_FOR_SHIPMENT: 'info',
  READY_FOR_PICK_UP: 'info',
  FULFILLED: 'info',
  PARTIALLY_FULFILLED: 'info',
  DELIVERED: 'success',
  PARTIALLY_DELIVERED: 'success',
  UNABLE_TO_DELIVER: 'danger',
  CANCELLED: 'danger',
  PARTIALLY_CANCELLED: 'danger',
  CANCEL_REQUESTED: 'warn',
  CANCEL_REJECTED: 'secondary',
  REFUNDED: 'secondary',
  PARTIALLY_REFUNDED: 'secondary',
  REFUND_REQUESTED: 'warn',
  REFUND_REQUEST_ACCEPTED: 'secondary',
  REFUND_REJECTED: 'secondary',
};

const PAYMENT_STATUS: Record<string, TagSeverity> = {
  PAID: 'success',
  WAITING: 'warn',
  PARTIALLY_PAID: 'warn',
  FAILED: 'danger',
  HAS_NO_PAYMENT: 'secondary',
};

/** Labels without a colour — they are read inside the order, never scanned down a list. */
const PLAIN_GROUPS = {
  paymentMethod: new Set([
    'CREDIT_CARD',
    'BANK_REDIRECT',
    'MONEY_ORDER',
    'CASH_ON_DELIVERY',
    'CREDIT_CARD_ON_DELIVERY',
    'CASH',
    'GIFT_CARD',
    'WALLET',
    'APP_PAYMENT',
    'BUY_ONLINE_PAY_AT_STORE',
    'DIRECT_DEBIT',
    'OTHER',
  ]),
  invoiceType: new Set(['SALE', 'REFUND']),
} as const;

/**
 * The parcel states the list can be filtered by — `IkasPackageStatuses.All` on the server, where any
 * other value is refused. Its order is the order an order moves through them.
 */
export const IKAS_PACKAGE_STATUSES = Object.keys(PACKAGE_STATUS);

export interface IkasTag {
  readonly label: string;
  readonly severity: TagSeverity;
}

function tagOf(
  group: 'packageStatus' | 'paymentStatus',
  severities: Record<string, TagSeverity>,
  value: string | null,
  t: TranslateFn,
): IkasTag | null {
  if (!value) return null;

  const severity = severities[value];
  return severity
    ? { label: t(`marketplace.ikas.${group}.${value}`), severity }
    : { label: value, severity: 'secondary' };
}

export const packageStatusTag = (value: string | null, t: TranslateFn) =>
  tagOf('packageStatus', PACKAGE_STATUS, value, t);

export const paymentStatusTag = (value: string | null, t: TranslateFn) =>
  tagOf('paymentStatus', PAYMENT_STATUS, value, t);

/** A payment method or an invoice type, named — or as ikas spells it, when this release does not know it. */
export function ikasLabel(group: keyof typeof PLAIN_GROUPS, value: string, t: TranslateFn): string {
  return PLAIN_GROUPS[group].has(value) ? t(`marketplace.ikas.${group}.${value}`) : value;
}
