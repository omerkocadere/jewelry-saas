import type { TrackedOrderListItemDto } from '@core/api/models';
import { describe, expect, it } from 'vitest';
import { termsBody } from './order-terms-body';

const ORDER = {
  id: 7,
  kind: 'NewSale',
  specialShipDate: '2026-10-30',
  isUrgent: true,
  note: 'Görsel atılacak',
  paymentNote: 'Görselden sonra havale',
  giftNote: 'Mutlu yıllar',
} as TrackedOrderListItemDto;

describe('termsBody', () => {
  it('sends what the order holds, changed in only the one place asked', () => {
    expect(termsBody(ORDER, { isUrgent: false })).toEqual({
      id: 7,
      specialShipDate: '2026-10-30',
      isUrgent: false,
      note: 'Görsel atılacak',
      paymentNote: 'Görselden sonra havale',
      giftNote: 'Mutlu yıllar',
    });
  });

  it('lets a change clear a value: a note emptied is null, not the old note', () => {
    const body = termsBody(ORDER, { note: null, specialShipDate: null });

    expect(body.note).toBeNull();
    expect(body.specialShipDate).toBeNull();
    expect(body.paymentNote).toBe('Görselden sonra havale');
  });
});
