import type { InvoicingMode, OrderInvoiceStateDto, OrderInvoiceStatus } from '@core/api/models';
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
  REFUNDED: 'secondary',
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
  // ikas's `InvoiceTypeEnum` is who the invoice was cut to, not what kind it is (schema docs and a live
  // order, 2026-10-01: "INDIVIDUAL"). An earlier guess of SALE/REFUND left every real one untranslated.
  invoiceType: new Set(['COMPANY', 'INDIVIDUAL', 'OTHER']),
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

/** An order's states as every screen draws them — the list's columns, the phone's row, the drawer. */
export interface IkasOrderTags {
  readonly packageTag: IkasTag | null;
  readonly paymentTag: IkasTag | null;
  /** The one state a row with room for one shows: the cancellation, else an unsettled payment, else the parcel. */
  readonly leadTag: IkasTag | null;
}

/** Payment states that are not the usual "paid" and say something the parcel does not. */
const UNSETTLED = new Set(['WAITING', 'PARTIALLY_PAID', 'FAILED', 'REFUNDED']);

/**
 * The states of one order, reconciled. ikas keeps three — the order's, the parcel's, the payment's —
 * and does not keep them consistent: a cash-on-delivery order cancelled before delivery still reads
 * payment WAITING (live, 2026-10-01: 48 of 50 cancelled orders), and `cancelledAt` stays empty. So the
 * order's own status decides: a cancelled order is cancelled on every screen, and a payment it never
 * took is "not collected" rather than awaited. A refund on it still shows — that money did move.
 */
export function orderTags(
  order: {
    status: string;
    packageStatus: string | null;
    paymentStatus: string | null;
    cancelledAt?: string | null;
  },
  t: TranslateFn,
): IkasOrderTags {
  const cancelled =
    order.status === 'CANCELLED' || order.packageStatus === 'CANCELLED' || !!order.cancelledAt;

  const packageTag: IkasTag | null = cancelled
    ? { label: t('marketplace.ikas.cancelled'), severity: 'danger' }
    : packageStatusTag(order.packageStatus, t);
  const paymentTag: IkasTag | null =
    cancelled && order.paymentStatus === 'WAITING'
      ? { label: t('marketplace.ikas.notCollected'), severity: 'secondary' }
      : paymentStatusTag(order.paymentStatus, t);
  const unsettled = !cancelled && UNSETTLED.has(order.paymentStatus ?? '');

  return { packageTag, paymentTag, leadTag: unsettled ? paymentTag : packageTag };
}

/** How far our own invoice has come, coloured by what it asks of the shop. */
const ORDER_INVOICE_STATUS: Record<OrderInvoiceStatus, TagSeverity> = {
  Issued: 'success',
  Sent: 'success',
  Pending: 'warn',
  Failed: 'danger',
  Unissuable: 'danger',
  InvoicedElsewhere: 'secondary',
};

/**
 * How loudly a mode says its invoices are not real ones: the demo amber, PayFlex's test environment blue.
 * Live says nothing — a real invoice needs no badge. Narrowed to the colours a tag and a message share,
 * so the list's banner takes it as it is.
 */
const NOT_LIVE_SEVERITY: Record<InvoicingMode, 'warn' | 'info' | null> = {
  Simulation: 'warn',
  PayFlexTest: 'info',
  PayFlexLive: null,
};

/** The colour of a mode whose invoices are not real ones, or null for live — and for no mode yet. */
export function notLiveSeverity(mode: InvoicingMode | undefined): 'warn' | 'info' | null {
  return mode ? NOT_LIVE_SEVERITY[mode] : null;
}

/** A demo or a test mode as a badge, named short; null for live, which needs none. */
export function invoicingModeTag(mode: InvoicingMode | undefined, t: TranslateFn): IkasTag | null {
  const severity = notLiveSeverity(mode);
  return severity ? { label: t(`marketplace.invoicing.modeShort.${mode}`), severity } : null;
}

/**
 * Our invoice for an order — the one KuyumSmart issued — as a tag. A demo or a test invoice says so in the
 * same tag: a list where a demo invoice reads "Kesildi" alone would be a list that lies.
 */
export function orderInvoiceTag(
  invoice: Pick<OrderInvoiceStateDto, 'status' | 'mode'> | null,
  t: TranslateFn,
): IkasTag | null {
  if (!invoice) return null;

  const status = t(`marketplace.invoicing.status.${invoice.status}`);
  const mode = invoicingModeTag(invoice.mode, t);
  return {
    label: mode ? `${status} · ${mode.label}` : status,
    severity: ORDER_INVOICE_STATUS[invoice.status],
  };
}

/**
 * Why an order cannot be invoiced here, from the server's error code — the last part of the key the
 * caller says it with. A code this release does not know gets the general reason rather than nothing.
 */
export function unissuableReason(
  errorCode: string | null | undefined,
): 'currency' | 'nothing' | 'other' {
  switch (errorCode) {
    case 'Invoicing.Order.UnsupportedCurrency':
      return 'currency';
    case 'Invoicing.Order.NothingToInvoice':
      return 'nothing';
    default:
      return 'other';
  }
}

/**
 * A refused attempt that PayFlex, asked well after, had never received. The code is the server's own, not
 * PayFlex's, and comes with no words of PayFlex's — the screen says what happened itself.
 */
export function isNeverArrived(errorCode: string | null | undefined): boolean {
  return errorCode === 'Invoicing.PayFlex.NeverArrived';
}

/** A payment method or an invoice type, named — or as ikas spells it, when this release does not know it. */
export function ikasLabel(group: keyof typeof PLAIN_GROUPS, value: string, t: TranslateFn): string {
  return PLAIN_GROUPS[group].has(value) ? t(`marketplace.ikas.${group}.${value}`) : value;
}
