import type {
  InvoiceStateDto,
  InvoiceStatus,
  InvoicingMode,
  SaleInvoiceBadgeDto,
} from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import type { TagSeverity } from 'primeng/types/tag';

/**
 * An invoice KuyumSmart issued, in words — whatever was sold: an online order or a fiş at the counter.
 * Both screens draw the same invoice, so both say it the same way.
 */

export interface InvoiceTag {
  readonly label: string;
  readonly severity: TagSeverity;
}

/** How far an invoice has come, coloured by what it asks of the shop. */
const INVOICE_STATUS: Record<InvoiceStatus, TagSeverity> = {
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
 * so a banner takes it as it is.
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
export function invoicingModeTag(
  mode: InvoicingMode | undefined,
  t: TranslateFn,
): InvoiceTag | null {
  const severity = notLiveSeverity(mode);
  return severity ? { label: t(`invoicing.modeShort.${mode}`), severity } : null;
}

/**
 * An invoice as a tag. A demo or a test invoice says so in the same tag: a list where a demo invoice reads
 * "Kesildi" alone would be a list that lies.
 */
export function invoiceTag(
  invoice: { status: InvoiceStatus | null; mode: InvoicingMode } | null,
  t: TranslateFn,
): InvoiceTag | null {
  if (!invoice?.status) return null;

  const status = t(`invoicing.status.${invoice.status}`);
  const mode = invoicingModeTag(invoice.mode, t);
  return {
    label: mode ? `${status} · ${mode.label}` : status,
    severity: INVOICE_STATUS[invoice.status],
  };
}

/** The invoice left its sale without one — PayFlex refused it, or it cannot be invoiced here. */
export function isUnresolved(status: InvoiceStatus | null | undefined): boolean {
  return status === 'Failed' || status === 'Unissuable';
}

/**
 * Why a sale cannot be invoiced here, from the server's error code — the last part of the key the
 * caller says it with. A code this release does not know gets the general reason rather than nothing.
 */
export function unissuableReason(
  errorCode: string | null | undefined,
): 'currency' | 'nothing' | 'other' {
  switch (errorCode) {
    case 'Invoicing.Invoice.UnsupportedCurrency':
      return 'currency';
    case 'Invoicing.Invoice.NothingToInvoice':
      return 'nothing';
    default:
      return 'other';
  }
}

/**
 * Why a sale gets no invoice from here, from the server's refusal code — the last part of the key the fiş's
 * screen says it with. Null for a code this release does not know, and for none: a reason said vaguely is
 * worse than no reason, so nothing is drawn.
 */
export function saleRefusalReason(
  refusal: string | null | undefined,
): 'customer' | 'exchange' | 'currency' | null {
  switch (refusal) {
    case 'Invoicing.Sale.CounterpartyRequired':
      return 'customer';
    case 'Invoicing.Sale.NotASale':
      return 'exchange';
    case 'Invoicing.Invoice.UnsupportedCurrency':
      return 'currency';
    default:
      return null;
  }
}

/**
 * A refused attempt that PayFlex, asked well after, had never received. The code is the server's own, not
 * PayFlex's, and comes with no words of PayFlex's — the screen says what happened itself.
 */
export function isNeverArrived(errorCode: string | null | undefined): boolean {
  return errorCode === 'Invoicing.PayFlex.NeverArrived';
}

/**
 * What a fiş's screens are told once its invoice has moved under the reader's hands — issued, refused, asked
 * after. Whoever just moved it is one who issues, so a refused one is theirs to try again.
 */
export function saleBadgeOf(invoice: InvoiceStateDto): SaleInvoiceBadgeDto {
  return {
    status: invoice.status,
    mode: invoice.mode,
    invoiceNumber: invoice.invoiceNumber,
    canIssue: isUnresolved(invoice.status),
  };
}
