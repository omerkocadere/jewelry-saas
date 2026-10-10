import type { InvoiceStateDto } from '@core/api/models';
import { describe, expect, it } from 'vitest';
import {
  invoiceTag,
  invoicingModeTag,
  isNeverArrived,
  isUnresolved,
  saleBadgeOf,
  saleRefusalReason,
  unissuableReason,
} from './invoice-labels';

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

  describe('the badge a fiş wears once its invoice moved', () => {
    const invoice = (status: InvoiceStateDto['status'], invoiceNumber: string | null) =>
      ({ status, mode: 'Simulation', invoiceNumber }) as InvoiceStateDto;

    it('carries the number of an issued invoice, and offers no second one', () => {
      expect(saleBadgeOf(invoice('Issued', 'DEMO-2026-000001'))).toEqual({
        status: 'Issued',
        mode: 'Simulation',
        invoiceNumber: 'DEMO-2026-000001',
        canIssue: false,
      });
    });

    it('leaves a refused one to be tried again', () => {
      expect(saleBadgeOf(invoice('Failed', null)).canIssue).toBe(true);
    });
  });
});
