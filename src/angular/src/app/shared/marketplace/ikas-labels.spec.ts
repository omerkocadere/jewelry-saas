import { describe, expect, it } from 'vitest';
import {
  IKAS_PACKAGE_STATUSES,
  ikasLabel,
  orderTags,
  packageStatusTag,
  paymentStatusTag,
} from './ikas-labels';

const t = (key: string) => `«${key}»`;

describe('ikas labels', () => {
  it('names a known parcel state in the reader’s language, coloured by what it asks of the tenant', () => {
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
      });
    });

    it('keeps a refund on a cancelled order beside the cancellation', () => {
      const tags = orderTags(order('CANCELLED', 'CANCELLED', 'REFUNDED'), t);

      expect(tags.packageTag?.label).toBe('«marketplace.ikas.cancelled»');
      expect(tags.paymentTag?.label).toBe('«marketplace.ikas.paymentStatus.REFUNDED»');
    });

    it('trusts the order over a parcel state ikas left behind', () => {
      expect(orderTags(order('CANCELLED', 'UNFULFILLED', 'WAITING'), t).packageTag?.label).toBe(
        '«marketplace.ikas.cancelled»',
      );
      expect(
        orderTags({ ...order('CREATED', 'UNFULFILLED', 'WAITING'), cancelledAt: '2026-10-01' }, t)
          .packageTag?.label,
      ).toBe('«marketplace.ikas.cancelled»');
    });

    // Every screen shows both, whatever the payment says: a paid order is not a parcel to forget.
    it('gives an open order its parcel and its payment, paid or not', () => {
      const waiting = orderTags(order('CREATED', 'UNFULFILLED', 'WAITING'), t);
      expect(waiting.packageTag?.label).toBe('«marketplace.ikas.packageStatus.UNFULFILLED»');
      expect(waiting.paymentTag?.label).toBe('«marketplace.ikas.paymentStatus.WAITING»');

      const paid = orderTags(order('CREATED', 'READY_FOR_SHIPMENT', 'PAID'), t);
      expect(paid.packageTag?.label).toBe('«marketplace.ikas.packageStatus.READY_FOR_SHIPMENT»');
      expect(paid.paymentTag?.label).toBe('«marketplace.ikas.paymentStatus.PAID»');
    });
  });

  it('names the invoice types ikas really sends — who it was cut to', () => {
    expect(ikasLabel('invoiceType', 'INDIVIDUAL', t)).toBe(
      '«marketplace.ikas.invoiceType.INDIVIDUAL»',
    );
    expect(ikasLabel('invoiceType', 'COMPANY', t)).toBe('«marketplace.ikas.invoiceType.COMPANY»');
    expect(ikasLabel('invoiceType', 'SALE', t)).toBe('SALE');
  });

  it('offers the filter exactly the parcel states the server accepts', () => {
    // `IkasPackageStatuses.All` in the Application layer — a value outside it is a 400.
    expect(IKAS_PACKAGE_STATUSES).toHaveLength(18);
    expect(new Set(IKAS_PACKAGE_STATUSES).size).toBe(18);
  });
});
