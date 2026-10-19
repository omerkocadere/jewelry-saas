import { formatPercent } from '@angular/common';
import type {
  InvoiceFiguresDto,
  InvoiceKind,
  InvoiceLineDto,
  InvoiceStatus,
  InvoicingMode,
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

/**
 * It was figured and sent from here — refused or not — so it has figures and a kind to show. An unissuable
 * row stores e-Arşiv only because the column takes a value, and one invoiced elsewhere was never the invoice.
 */
export function isFigured(status: InvoiceStatus | null | undefined): boolean {
  return !!status && status !== 'Unissuable' && status !== 'InvoicedElsewhere';
}

/** e-Arşiv or e-Fatura, in words — null for a sale never sent from here, which has no kind to name. */
export function invoiceKindText(
  invoice: { status: InvoiceStatus | null; kind: InvoiceKind } | null | undefined,
  t: TranslateFn,
): string | null {
  return invoice && isFigured(invoice.status) ? t(`invoicing.kind.${invoice.kind}`) : null;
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

/** One row of an invoice's figures: the line, and the words and the rate it is printed with. */
export interface FigureRow {
  readonly line: InvoiceLineDto;
  readonly name: string;
  /** The share the split was made by, on the workmanship line of a split invoice; null on every other row. */
  readonly note: string | null;
  readonly rate: string;
}

/**
 * A percentage the way the reader's language writes it — "%12,5", "12.5%", "12,5 %" — never the raw number, which
 * prints "12.5" in all three. The share box beside it writes the same decimal ("12,5") but keeps the fixed " %" every
 * percentage box in the app has, so only the sign's place can differ.
 */
export function percentText(percent: number, locale: string): string {
  return formatPercent(percent / 100, locale, '1.0-2');
}

/**
 * The rows of an invoice's figures, one per line, in the order the invoice prints them.
 *
 * <p>A thing sold is named as the invoice names it, and so is an exempt invoice's product, which its two lines are
 * named for; the metal and the workmanship of a special-base one are in the reader's language.</p>
 *
 * <p>The share is noted on the workmanship line of a split invoice. An exempt invoice names that line for the
 * product, so the note says what the share is of ("işçilik %30"); on the others the line already says workmanship,
 * and the note says only that it is a share ("pay %20"). Either way it is labelled — beside the VAT rate column's
 * "%20" a bare "%20" would be two figures to tell apart.</p>
 */
export function figureRows(
  figures: InvoiceFiguresDto,
  t: TranslateFn,
  locale: string,
): FigureRow[] {
  const { scheme, laborSharePercent: share } = figures;
  const exempt = scheme === 'GoldExempt';
  const noteKey = exempt ? 'invoicing.laborShare' : 'invoicing.share';

  return figures.lines.map((line) => ({
    line,
    name: line.kind === 'Goods' || exempt ? line.name : t(`invoicing.line.${line.kind}`),
    note:
      line.kind === 'Labor' && share !== null
        ? t(noteKey, { percent: percentText(share, locale) })
        : null,
    rate: percentText(line.vatPercent, locale),
  }));
}

/**
 * A refused attempt that PayFlex, asked well after, had never received. The code is the server's own, not
 * PayFlex's, and comes with no words of PayFlex's — the screen says what happened itself.
 */
export function isNeverArrived(errorCode: string | null | undefined): boolean {
  return errorCode === 'Invoicing.PayFlex.NeverArrived';
}
