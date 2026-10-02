import { describe, expect, it } from 'vitest';
import {
  IKAS_PACKAGE_STATUSES,
  ikasLabel,
  invoicingModeTag,
  orderInvoiceTag,
  orderTags,
  packageStatusTag,
  paymentStatusTag,
  unissuableReason,
} from './ikas-labels';

const t = (key: string) => `«${key}»`;

describe('ikas labels', () => {
  it('names a known parcel state in the reader’s language, coloured by what it asks of the shop', () => {
    expect(packageStatusTag('UNFULFILLED', t)).toEqual({
      label: '«marketplace.ikas.packageStatus.UNFULFILLED»',
      severity: 'warn',
    });
    expect(packageStatusTag('DELIVERED', t)?.severity).toBe('success');
    expect(packageStatusTag('CANCELLED', t)?.severity).toBe('danger');
  });

  it('shows a state ikas added after this release as ikas spells it, rather than as a blank', () => {
    expect(packageStatusTag('LOST_IN_SPACE', t)).toEqual({
      label: 'LOST_IN_SPACE',
      severity: 'secondary',
    });
    expect(ikasLabel('paymentMethod', 'CARRIER_PIGEON', t)).toBe('CARRIER_PIGEON');
  });

  it('draws no tag where ikas sent no state', () => {
    expect(packageStatusTag(null, t)).toBeNull();
    expect(paymentStatusTag(null, t)).toBeNull();
  });

  it('names a refund ikas reports on the payment', () => {
    expect(paymentStatusTag('REFUNDED', t)).toEqual({
      label: '«marketplace.ikas.paymentStatus.REFUNDED»',
      severity: 'secondary',
    });
  });

  /**
   * Live, 2026-10-01: 48 of 50 cancelled orders still read payment WAITING — a cash-on-delivery order
   * cancelled before it was delivered, whose money ikas never marks as anything else.
   */
  describe('orderTags', () => {
    const order = (status: string, packageStatus: string | null, paymentStatus: string | null) => ({
      status,
      packageStatus,
      paymentStatus,
    });

    it('calls a cancelled order cancelled, and its never-taken payment not collected', () => {
      expect(orderTags(order('CANCELLED', 'CANCELLED', 'WAITING'), t)).toEqual({
        packageTag: { label: '«marketplace.ikas.cancelled»', severity: 'danger' },
        paymentTag: { label: '«marketplace.ikas.notCollected»', severity: 'secondary' },
        leadTag: { label: '«marketplace.ikas.cancelled»', severity: 'danger' },
      });
    });

    it('keeps a refund on a cancelled order, and still leads with the cancellation', () => {
      const tags = orderTags(order('CANCELLED', 'CANCELLED', 'REFUNDED'), t);

      expect(tags.paymentTag?.label).toBe('«marketplace.ikas.paymentStatus.REFUNDED»');
      expect(tags.leadTag?.label).toBe('«marketplace.ikas.cancelled»');
    });

    it('trusts the order over a parcel state ikas left behind', () => {
      expect(orderTags(order('CANCELLED', 'UNFULFILLED', 'WAITING'), t).packageTag?.label).toBe(
        '«marketplace.ikas.cancelled»',
      );
      expect(
        orderTags({ ...order('CREATED', 'UNFULFILLED', 'WAITING'), cancelledAt: '2026-10-01' }, t)
          .leadTag?.label,
      ).toBe('«marketplace.ikas.cancelled»');
    });

    it('leads an open order with the payment while it is not in, else with the parcel', () => {
      expect(orderTags(order('CREATED', 'UNFULFILLED', 'WAITING'), t).leadTag?.label).toBe(
        '«marketplace.ikas.paymentStatus.WAITING»',
      );
      expect(orderTags(order('CREATED', 'READY_FOR_SHIPMENT', 'PAID'), t).leadTag?.label).toBe(
        '«marketplace.ikas.packageStatus.READY_FOR_SHIPMENT»',
      );
    });
  });

  it('names the invoice types ikas really sends — who it was cut to', () => {
    expect(ikasLabel('invoiceType', 'INDIVIDUAL', t)).toBe('«marketplace.ikas.invoiceType.INDIVIDUAL»');
    expect(ikasLabel('invoiceType', 'COMPANY', t)).toBe('«marketplace.ikas.invoiceType.COMPANY»');
    expect(ikasLabel('invoiceType', 'SALE', t)).toBe('SALE');
  });

  describe('our invoice', () => {
    it('is no tag when there is none', () => {
      expect(orderInvoiceTag(null, t)).toBeNull();
    });

    it('says a demo or a test invoice is one, in the same tag', () => {
      expect(orderInvoiceTag({ status: 'Issued', mode: 'Simulation' }, t)).toEqual({
        label: '«marketplace.invoicing.status.Issued» · «marketplace.invoicing.modeShort.Simulation»',
        severity: 'success',
      });
      expect(orderInvoiceTag({ status: 'Sent', mode: 'PayFlexTest' }, t)?.label).toBe(
        '«marketplace.invoicing.status.Sent» · «marketplace.invoicing.modeShort.PayFlexTest»',
      );
    });

    it('needs no badge for a real invoice', () => {
      expect(orderInvoiceTag({ status: 'Issued', mode: 'PayFlexLive' }, t)?.label).toBe(
        '«marketplace.invoicing.status.Issued»',
      );
    });

    it('is coloured by what it asks of the shop: amber under way, red refused', () => {
      expect(orderInvoiceTag({ status: 'Pending', mode: 'PayFlexLive' }, t)?.severity).toBe('warn');
      expect(orderInvoiceTag({ status: 'Failed', mode: 'PayFlexLive' }, t)?.severity).toBe('danger');
      expect(orderInvoiceTag({ status: 'Unissuable', mode: 'PayFlexLive' }, t)?.severity).toBe('danger');
      expect(orderInvoiceTag({ status: 'InvoicedElsewhere', mode: 'PayFlexLive' }, t)?.severity).toBe(
        'secondary',
      );
    });

    it('badges a demo amber and a test blue, and a live one — or none yet — not at all', () => {
      expect(invoicingModeTag('Simulation', t)).toEqual({
        label: '«marketplace.invoicing.modeShort.Simulation»',
        severity: 'warn',
      });
      expect(invoicingModeTag('PayFlexTest', t)?.severity).toBe('info');
      expect(invoicingModeTag('PayFlexLive', t)).toBeNull();
      expect(invoicingModeTag(undefined, t)).toBeNull();
    });

    it('says why an order cannot be invoiced here, and something general for a code it does not know', () => {
      expect(unissuableReason('Invoicing.Order.UnsupportedCurrency')).toBe('currency');
      expect(unissuableReason('Invoicing.Order.NothingToInvoice')).toBe('nothing');
      expect(unissuableReason('Invoicing.Order.SomethingNew')).toBe('other');
      expect(unissuableReason(null)).toBe('other');
    });
  });

  it('offers the filter exactly the parcel states the server accepts', () => {
    // `IkasPackageStatuses.All` in the Application layer — a value outside it is a 400.
    expect(IKAS_PACKAGE_STATUSES).toHaveLength(18);
    expect(new Set(IKAS_PACKAGE_STATUSES).size).toBe(18);
  });
});
