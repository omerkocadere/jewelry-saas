import { formatPercent } from '@angular/common';
import type {
  InvoiceFiguresDto,
  InvoiceKind,
  InvoiceLineDto,
  InvoiceStatus,
  InvoicingMode,
  OrderClosure,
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
  Deferred: 'secondary',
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

/** The channel closed the whole order, not a part of it — nothing of it is left to invoice. */
function isFullClosure(
  closure: OrderClosure | null | undefined,
): closure is 'Cancelled' | 'Refunded' {
  return closure === 'Cancelled' || closure === 'Refunded';
}

/** The channel closed part of the order; the rest of it stands. */
function isPartialClosure(
  closure: OrderClosure | null | undefined,
): closure is 'PartiallyCancelled' | 'PartiallyRefunded' {
  return closure === 'PartiallyCancelled' || closure === 'PartiallyRefunded';
}

/** The server's refusal of an order ikas closed in part — what a row the automatic run met one with records. */
const PARTLY_CLOSED = 'Invoicing.Order.PartlyClosed';

/**
 * An invoice as a tag. A demo or a test invoice says so in the same tag: a list where a demo invoice reads
 * "Kesildi" alone would be a list that lies.
 *
 * <p>An order with no invoice that the channel cancelled or refunded in full needs none, and says so in
 * place of the status that asks the owner for one — there is no invoice, so no mode to badge either. A part
 * closed one keeps its status and names the closure beside it ("Kesilemedi · Kısmen iade edildi"): the rest
 * still needs its invoice, from elsewhere, and the closure is why. An issued invoice keeps its tag whatever
 * ikas did: that one is warned about, not renamed.</p>
 */
export function invoiceTag(
  invoice: {
    status: InvoiceStatus | null;
    mode: InvoicingMode;
    closure?: OrderClosure | null;
  } | null,
  t: TranslateFn,
): InvoiceTag | null {
  if (!invoice?.status) return null;

  if (needsNoInvoice(invoice)) {
    return {
      label: t(`invoicing.noInvoiceNeeded.${invoice.closure}`),
      severity: 'secondary',
    };
  }

  const parts = [t(`invoicing.status.${invoice.status}`)];
  if (mayBeIssued(invoice.status) && isPartialClosure(invoice.closure)) {
    parts.push(closureText(invoice.closure, t));
  }
  const mode = invoicingModeTag(invoice.mode, t);
  if (mode) parts.push(mode.label);

  return { label: parts.join(' · '), severity: INVOICE_STATUS[invoice.status] };
}

/**
 * It was figured and sent from here — refused or not — so it has figures and a kind to show. An unissuable
 * row stores e-Arşiv only because the column takes a value, and one invoiced elsewhere was never the invoice.
 *
 * <p>A held order is either: held after a refusal it still carries what was figured, held after
 * "unissuable" it carries nothing. The row says which, not a remembered earlier status — so the caller
 * says whether it carries figures.</p>
 */
export function isFigured(
  status: InvoiceStatus | null | undefined,
  carriesFigures = true,
): boolean {
  if (status === 'Deferred') return carriesFigures;
  return !!status && status !== 'Unissuable' && status !== 'InvoicedElsewhere';
}

/**
 * An invoice figured — it has lines to show. A list row has only the total, which a figured invoice
 * never has at nil: nothing to invoice is "unissuable".
 */
function carriesFigures(invoice: {
  total?: number;
  figures?: { lines: readonly unknown[] };
}): boolean {
  return invoice.figures ? invoice.figures.lines.length > 0 : (invoice.total ?? 1) > 0;
}

/** e-Arşiv or e-Fatura, in words — null for a sale never sent from here, which has no kind to name. */
export function invoiceKindText(
  invoice:
    | {
        status: InvoiceStatus | null;
        kind: InvoiceKind;
        total?: number;
        figures?: { lines: readonly unknown[] };
      }
    | null
    | undefined,
  t: TranslateFn,
): string | null {
  return invoice && isFigured(invoice.status, carriesFigures(invoice))
    ? t(`invoicing.kind.${invoice.kind}`)
    : null;
}

/**
 * The invoice left its sale without one and the owner has something to do — PayFlex refused it, or it
 * cannot be invoiced here. The lists, the bell and a fiş's badge ask this; an order held for now is not one.
 */
export function isUnresolved(status: InvoiceStatus | null | undefined): boolean {
  return status === 'Failed' || status === 'Unissuable';
}

/**
 * The order has no invoice and one may still be issued from here: the unresolved, and the held. The issuing
 * paths of an online order ask this; a fiş never holds an invoice, so its screens keep {@link isUnresolved}.
 */
export function mayBeIssued(status: InvoiceStatus | null | undefined): boolean {
  return isUnresolved(status) || status === 'Deferred';
}

/**
 * The order has no invoice and the channel cancelled or refunded all of it: none is needed, so nothing that asks the
 * owner for one applies — a refusal's help, the hold, "invoiced elsewhere". A part closed order still needs its
 * invoice — from elsewhere, never from here ({@link isPartlyClosed}) — so it keeps the hold and "invoiced elsewhere".
 */
export function needsNoInvoice<
  T extends { status: InvoiceStatus | null; closure?: OrderClosure | null },
>(invoice: T | null | undefined): invoice is T & { closure: 'Cancelled' | 'Refunded' } {
  return !!invoice && mayBeIssued(invoice.status) && isFullClosure(invoice.closure);
}

/**
 * The order has no invoice and the channel cancelled or refunded part of it. The rest still needs its invoice, but
 * never from here: ikas keeps the total as it was, and how the shipping and discounts fall on what stands is not ours
 * to guess. So no retry can work — the owner invoices it elsewhere and says so, or holds it.
 *
 * <p>Known from the closure the check recorded on the row, or — before it has — from the refusal the row was
 * recorded with. A row since closed in full needs no invoice at all, which {@link needsNoInvoice} says.</p>
 */
export function isPartlyClosed(
  invoice: {
    status: InvoiceStatus | null;
    closure?: OrderClosure | null;
    errorCode?: string | null;
  } | null,
): boolean {
  return (
    !!invoice &&
    mayBeIssued(invoice.status) &&
    !isFullClosure(invoice.closure) &&
    (isPartialClosure(invoice.closure) || invoice.errorCode === PARTLY_CLOSED)
  );
}

/** The channel closed the order, all or in part, in words. */
export function closureText(closure: OrderClosure, t: TranslateFn): string {
  return t(`invoicing.closure.${closure}`);
}

/**
 * The channel closed an order whose invoice stands and the owner has not yet said it is dealt with — the
 * invoice exists at PayFlex, so a cancellation or refund may want a document the shop writes by hand.
 */
export function hasOpenClosure(
  invoice: {
    status: InvoiceStatus | null;
    closure?: OrderClosure | null;
    closureHandledAt?: string | null;
  } | null,
): boolean {
  return (
    !!invoice?.closure &&
    !invoice.closureHandledAt &&
    (invoice.status === 'Issued' || invoice.status === 'Sent')
  );
}

/**
 * Why a sale cannot be invoiced here, from the server's error code — the last part of the key the
 * caller says it with. A code this release does not know gets the general reason rather than nothing.
 */
export function unissuableReason(
  errorCode: string | null | undefined,
): 'currency' | 'nothing' | 'partlyClosed' | 'other' {
  switch (errorCode) {
    case 'Invoicing.Invoice.UnsupportedCurrency':
      return 'currency';
    case 'Invoicing.Invoice.NothingToInvoice':
      return 'nothing';
    case PARTLY_CLOSED:
      return 'partlyClosed';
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
