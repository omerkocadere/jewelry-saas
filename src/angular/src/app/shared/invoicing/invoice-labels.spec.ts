import { registerLocaleData } from '@angular/common';
import localeDe from '@angular/common/locales/de';
import localeTr from '@angular/common/locales/tr';
import type { InvoiceFiguresDto, InvoiceLineDto } from '@core/api/models';
import { describe, expect, it } from 'vitest';
import {
  closureText,
  figureRows,
  invoiceKindText,
  invoiceTag,
  invoicingModeTag,
  isNeverArrived,
  isPartlyClosed,
  isUnresolved,
  mayBeIssued,
  percentText,
  saleRefusalReason,
  unissuableReason,
} from './invoice-labels';

registerLocaleData(localeTr, 'tr-TR');
registerLocaleData(localeDe, 'de-DE');

const t = (key: string) => `«${key}»`;

describe('invoice labels', () => {
  it('is no tag when there is no invoice — or a badge that only offers one', () => {
    expect(invoiceTag(null, t)).toBeNull();
    expect(invoiceTag({ status: null, mode: 'Simulation' }, t)).toBeNull();
  });

  it('says a demo or a test invoice is one, in the same tag', () => {
    expect(invoiceTag({ status: 'Issued', mode: 'Simulation' }, t)).toEqual({
      label: '«invoicing.status.Issued» · «invoicing.modeShort.Simulation»',
      severity: 'success',
    });
    expect(invoiceTag({ status: 'Sent', mode: 'PayFlexTest' }, t)?.label).toBe(
      '«invoicing.status.Sent» · «invoicing.modeShort.PayFlexTest»',
    );
  });

  it('needs no badge for a real invoice', () => {
    expect(invoiceTag({ status: 'Issued', mode: 'PayFlexLive' }, t)?.label).toBe(
      '«invoicing.status.Issued»',
    );
  });

  it('is coloured by what it asks of the shop: amber under way, red refused', () => {
    expect(invoiceTag({ status: 'Pending', mode: 'PayFlexLive' }, t)?.severity).toBe('warn');
    expect(invoiceTag({ status: 'Failed', mode: 'PayFlexLive' }, t)?.severity).toBe('danger');
    expect(invoiceTag({ status: 'Unissuable', mode: 'PayFlexLive' }, t)?.severity).toBe('danger');
    expect(invoiceTag({ status: 'InvoicedElsewhere', mode: 'PayFlexLive' }, t)?.severity).toBe(
      'secondary',
    );
  });

  it('badges a demo amber and a test blue, and a live one — or none yet — not at all', () => {
    expect(invoicingModeTag('Simulation', t)).toEqual({
      label: '«invoicing.modeShort.Simulation»',
      severity: 'warn',
    });
    expect(invoicingModeTag('PayFlexTest', t)?.severity).toBe('info');
    expect(invoicingModeTag('PayFlexLive', t)).toBeNull();
    expect(invoicingModeTag(undefined, t)).toBeNull();
  });

  it('says why a sale cannot be invoiced here, and something general for a code it does not know', () => {
    expect(unissuableReason('Invoicing.Invoice.UnsupportedCurrency')).toBe('currency');
    expect(unissuableReason('Invoicing.Invoice.NothingToInvoice')).toBe('nothing');
    expect(unissuableReason('Invoicing.Invoice.SomethingNew')).toBe('other');
    expect(unissuableReason(null)).toBe('other');
  });

  it('says why a sale gets no invoice — and nothing for a reason it does not know', () => {
    expect(saleRefusalReason('Invoicing.Sale.CounterpartyRequired')).toBe('customer');
    expect(saleRefusalReason('Invoicing.Sale.NotASale')).toBe('exchange');
    expect(saleRefusalReason('Invoicing.Invoice.UnsupportedCurrency')).toBe('currency');
    // Said vaguely, a reason is worse than none: the note is not drawn at all.
    expect(saleRefusalReason('Invoicing.Sale.SomethingNew')).toBeNull();
    expect(saleRefusalReason(null)).toBeNull();
    expect(saleRefusalReason(undefined)).toBeNull();
  });

  it('knows an attempt PayFlex never received from one it refused', () => {
    expect(isNeverArrived('Invoicing.PayFlex.NeverArrived')).toBe(true);
    expect(isNeverArrived('Invoicing.PayFlex.Refused')).toBe(false);
  });

  it('counts a refused invoice and an uninvoiceable sale as still to be resolved, and nothing else', () => {
    expect(isUnresolved('Failed')).toBe(true);
    expect(isUnresolved('Unissuable')).toBe(true);
    expect(isUnresolved('Issued')).toBe(false);
    expect(isUnresolved('Pending')).toBe(false);
    expect(isUnresolved(null)).toBe(false);
    expect(isUnresolved(undefined)).toBe(false);
  });

  it('may still be issued from here when it has no invoice: refused, unissuable or held — and no other', () => {
    expect(mayBeIssued('Failed')).toBe(true);
    expect(mayBeIssued('Unissuable')).toBe(true);
    expect(mayBeIssued('Deferred')).toBe(true);
    expect(mayBeIssued('Pending')).toBe(false);
    expect(mayBeIssued('Sent')).toBe(false);
    expect(mayBeIssued('Issued')).toBe(false);
    expect(mayBeIssued('InvoicedElsewhere')).toBe(false);
    expect(mayBeIssued(null)).toBe(false);
    expect(mayBeIssued(undefined)).toBe(false);
  });

  it('does not ask the owner anything of a held invoice — it is not unresolved', () => {
    expect(isUnresolved('Deferred')).toBe(false);
  });

  it('colours a held invoice quiet grey', () => {
    expect(invoiceTag({ status: 'Deferred', mode: 'PayFlexLive' }, t)).toEqual({
      label: '«invoicing.status.Deferred»',
      severity: 'secondary',
    });
  });

  it('says an order cancelled or refunded in full needs no invoice, wherever it has none', () => {
    for (const status of ['Failed', 'Unissuable', 'Deferred'] as const) {
      expect(invoiceTag({ status, mode: 'Simulation', closure: 'Cancelled' }, t)).toEqual({
        label: '«invoicing.noInvoiceNeeded.Cancelled»',
        severity: 'secondary',
      });
    }
    expect(
      invoiceTag({ status: 'Failed', mode: 'PayFlexLive', closure: 'Refunded' }, t)?.label,
    ).toBe('«invoicing.noInvoiceNeeded.Refunded»');
  });

  it('keeps a part-closed order’s status and names the closure beside it — the rest is invoiced elsewhere', () => {
    expect(
      invoiceTag({ status: 'Failed', mode: 'PayFlexLive', closure: 'PartiallyRefunded' }, t),
    ).toEqual({
      label: '«invoicing.status.Failed» · «invoicing.closure.PartiallyRefunded»',
      severity: 'danger',
    });
    // The mode's badge still comes last on an invoice that is not a real one.
    expect(
      invoiceTag({ status: 'Deferred', mode: 'PayFlexTest', closure: 'PartiallyCancelled' }, t)
        ?.label,
    ).toBe(
      '«invoicing.status.Deferred» · «invoicing.closure.PartiallyCancelled» · «invoicing.modeShort.PayFlexTest»',
    );
  });

  it('leaves an issued invoice’s tag alone whatever ikas closed — that one is warned about, not renamed', () => {
    expect(
      invoiceTag({ status: 'Issued', mode: 'PayFlexLive', closure: 'PartiallyRefunded' }, t)?.label,
    ).toBe('«invoicing.status.Issued»');
    expect(
      invoiceTag({ status: 'Issued', mode: 'PayFlexLive', closure: 'Cancelled' }, t)?.label,
    ).toBe('«invoicing.status.Issued»');
    expect(invoiceTag({ status: 'Failed', mode: 'PayFlexLive', closure: null }, t)?.label).toBe(
      '«invoicing.status.Failed»',
    );
  });

  it('knows an order ikas closed in part — by the closure recorded, or by the refusal it was recorded with', () => {
    for (const status of ['Failed', 'Unissuable', 'Deferred'] as const) {
      expect(isPartlyClosed({ status, closure: 'PartiallyCancelled' })).toBe(true);
    }
    expect(
      isPartlyClosed({ status: 'Unissuable', errorCode: 'Invoicing.Order.PartlyClosed' }),
    ).toBe(true);
    expect(
      isPartlyClosed({
        status: 'Deferred',
        closure: null,
        errorCode: 'Invoicing.Order.PartlyClosed',
      }),
    ).toBe(true);
    // Closed whole since: none is needed at all, which is another thing to say.
    expect(
      isPartlyClosed({
        status: 'Unissuable',
        closure: 'Refunded',
        errorCode: 'Invoicing.Order.PartlyClosed',
      }),
    ).toBe(false);
    // An invoice that stands is warned about, not refused.
    expect(isPartlyClosed({ status: 'Issued', closure: 'PartiallyRefunded' })).toBe(false);
    expect(isPartlyClosed({ status: 'Failed', closure: null, errorCode: '1200' })).toBe(false);
    expect(isPartlyClosed(null)).toBe(false);
  });

  it('says why a part-closed order cannot be invoiced here', () => {
    expect(unissuableReason('Invoicing.Order.PartlyClosed')).toBe('partlyClosed');
  });

  it('names a closure in words', () => {
    expect(closureText('PartiallyRefunded', t)).toBe('«invoicing.closure.PartiallyRefunded»');
  });

  it('names the kind of a held invoice only while it carries figures', () => {
    expect(invoiceKindText({ status: 'Deferred', kind: 'EArchive', total: 100 }, t)).toBe(
      '«invoicing.kind.EArchive»',
    );
    // Held after "unissuable": nothing was figured, and the kind is the column's filler.
    expect(invoiceKindText({ status: 'Deferred', kind: 'EArchive', total: 0 }, t)).toBeNull();
    expect(
      invoiceKindText({ status: 'Deferred', kind: 'EArchive', figures: { lines: [] } }, t),
    ).toBeNull();
  });

  it('names the kind of an invoice sent from here — refused or not — and of nothing else', () => {
    expect(invoiceKindText({ status: 'Issued', kind: 'EInvoice' }, t)).toBe('«invoicing.kind.EInvoice»');
    expect(invoiceKindText({ status: 'Failed', kind: 'EArchive' }, t)).toBe('«invoicing.kind.EArchive»');
    // An unissuable row stores e-Arşiv only because the column takes a value.
    expect(invoiceKindText({ status: 'Unissuable', kind: 'EArchive' }, t)).toBeNull();
    expect(invoiceKindText({ status: 'InvoicedElsewhere', kind: 'EInvoice' }, t)).toBeNull();
    expect(invoiceKindText(null, t)).toBeNull();
    expect(invoiceKindText(undefined, t)).toBeNull();
  });
});

describe('invoice figure rows', () => {
  // Words with their figures, so what a row says is what is asserted.
  const tp = (key: string, params?: Record<string, unknown>) =>
    params ? `${key} ${Object.values(params).join(' ')}` : `«${key}»`;

  const line = (over: Partial<InvoiceLineDto>): InvoiceLineDto => ({
    kind: 'Goods',
    name: 'Ring',
    amount: 100,
    vatPercent: 20,
    vat: 20,
    ...over,
  });

  const figures = (over: Partial<InvoiceFiguresDto>): InvoiceFiguresDto => ({
    scheme: 'GoldExempt',
    total: 1_000,
    laborSharePercent: 30,
    vatPercent: 20,
    vat: 50,
    lines: [
      line({ kind: 'Gold', name: 'Pendant', vatPercent: 0, vat: 0 }),
      line({ kind: 'Labor', name: 'Pendant işçiliği' }),
    ],
    ...over,
  });

  it('writes a percentage the way the reader’s language does — never the raw number', () => {
    expect(percentText(20, 'en-US')).toBe('20%');
    expect(percentText(20, 'tr-TR')).toBe('%20');
    expect(percentText(20, 'de-DE').replace(/\u00a0/g, ' ')).toBe('20 %');
    // A share may have two decimals (the settings allow 0,01 – 30); the PDF and the share box print "12,5".
    expect(percentText(12.5, 'tr-TR')).toBe('%12,5');
    expect(percentText(12.5, 'en-US')).toBe('12.5%');
  });

  it('names an exempt invoice’s lines as the server does, and notes the share as workmanship’s', () => {
    const rows = figureRows(figures({}), tp, 'tr-TR');

    expect(rows.map((r) => r.name)).toEqual(['Pendant', 'Pendant işçiliği']);
    expect(rows.map((r) => r.note)).toEqual([null, 'invoicing.laborShare %30']);
    expect(rows.map((r) => r.rate)).toEqual(['%0', '%20']);
  });

  it('names a special-base invoice’s metal and workmanship in the reader’s language, and labels its share', () => {
    const rows = figureRows(
      figures({
        scheme: 'SilverSpecialBase',
        laborSharePercent: 12.5,
        lines: [line({ kind: 'Silver', vatPercent: 0, vat: 0 }), line({ kind: 'Labor' })],
      }),
      tp,
      'tr-TR',
    );

    expect(rows.map((r) => r.name)).toEqual(['«invoicing.line.Silver»', '«invoicing.line.Labor»']);
    // Labelled, and a figure of the reader's own language — not "12.5".
    expect(rows[1].note).toBe('invoicing.share %12,5');
  });

  it('names a standard invoice’s lines for what was sold and notes no share', () => {
    const rows = figureRows(
      figures({
        scheme: 'Standard',
        laborSharePercent: null,
        lines: [line({ name: 'Ring' }), line({ name: 'Chain' })],
      }),
      tp,
      'en-US',
    );

    expect(rows.map((r) => r.name)).toEqual(['Ring', 'Chain']);
    expect(rows.every((r) => r.note === null)).toBe(true);
  });
});
