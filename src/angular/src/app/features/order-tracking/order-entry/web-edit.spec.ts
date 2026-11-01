import { describe, expect, it } from 'vitest';
import {
  amountLeftBehind,
  changesWhatIkasOwns,
  markSwitchState,
  marksOnSave,
  piecesSum,
  productChanged,
  unmarksOnSave,
  type OrderSave,
} from './web-edit';

describe('markSwitchState', () => {
  it('a changed web order is marked and the switch cannot be turned off', () =>
    expect(markSwitchState(true, true, false)).toEqual({ on: true, locked: true }));
  it('a WhatsApp order keeps what the tenant set', () =>
    expect(markSwitchState(false, true, false)).toEqual({ on: false, locked: false }));
  it('a web order with no change may be handed back to ikas', () =>
    expect(markSwitchState(true, false, true)).toEqual({ on: true, locked: false }));
});

describe('marksOnSave', () => {
  it('warns only on a changed web order not yet marked', () => {
    expect(marksOnSave(true, true, false)).toBe(true);
    expect(marksOnSave(true, true, true)).toBe(false);
    expect(marksOnSave(false, true, false)).toBe(false);
    expect(marksOnSave(true, false, false)).toBe(false);
  });
});

describe('unmarksOnSave', () => {
  it('only a marked web order saved with the switch off', () => {
    expect(unmarksOnSave(true, true, false)).toBe(true);
    expect(unmarksOnSave(true, true, true)).toBe(false);
    expect(unmarksOnSave(true, false, false)).toBe(false);
    expect(unmarksOnSave(false, true, false)).toBe(false);
  });
});

describe('changesWhatIkasOwns', () => {
  const saved: OrderSave = {
    orderedAt: null,
    customerName: 'Ayşe Yılmaz',
    phone: '05321234567',
    city: 'İstanbul',
    district: 'Kadıköy',
    addressLine: 'Moda Cd. 5',
    paymentMethod: 'CreditCard',
    paymentStatus: 'Received',
    paymentNote: null,
    shippingFee: 0,
    giftNote: null,
    note: null,
    specialShipDate: null,
    isUrgent: false,
    total: 1859,
    lines: [
      {
        id: 7,
        catalogProductId: 3,
        quantity: 1,
        unitPrice: 1859,
        personalization: 'Ayşe',
        choices: [
          { field: 'ChainType', option: 'Zincir Uzunluğu', value: '45 cm' },
          { field: 'Plating', option: null, value: 'GOLD' },
        ],
        fontByImage: false,
      },
    ],
  };

  it('is false for the order as it was read', () =>
    expect(changesWhatIkasOwns(saved, structuredClone(saved))).toBe(false));

  it('is false when only the tenant’s terms change — urgency, ship-after day, notes, whether the money came', () =>
    expect(
      changesWhatIkasOwns(saved, {
        ...saved,
        isUrgent: true,
        specialShipDate: '2026-11-02',
        note: 'Görsel bekleniyor',
        paymentNote: 'Havale',
        paymentStatus: 'Awaiting',
      }),
    ).toBe(false));

  it('is true for the payment method', () =>
    expect(changesWhatIkasOwns(saved, { ...saved, paymentMethod: 'BankTransfer' })).toBe(true));

  it('is false when only "Görsele göre punta" is ticked — the tenant’s, kept by the sync', () => {
    const [piece] = saved.lines;
    expect(changesWhatIkasOwns(saved, { ...saved, lines: [{ ...piece, fontByImage: true }] })).toBe(
      false,
    );
  });

  it('is true for the address, the amount, the gift note or the day it was placed', () => {
    expect(changesWhatIkasOwns(saved, { ...saved, addressLine: 'Moda Cd. 7' })).toBe(true);
    expect(changesWhatIkasOwns(saved, { ...saved, total: 1700 })).toBe(true);
    expect(changesWhatIkasOwns(saved, { ...saved, giftNote: 'İyi ki doğdun' })).toBe(true);
    expect(changesWhatIkasOwns(saved, { ...saved, orderedAt: '2026-10-20T09:00:00.000Z' })).toBe(
      true,
    );
  });

  // The form lays a piece's choices out in its lists' order, a blank list among them; the order read holds them in
  // ikas's, with no blank.
  it('is false for the same choices in another order or beside a blank list, true for a charm changed', () => {
    const [piece] = saved.lines;
    const charms = (...values: (string | null)[]): OrderSave => ({
      ...saved,
      lines: [
        {
          ...piece,
          choices: values.map((value, i) => ({
            field: 'Figure',
            option: `${i + 1}. CHARM`,
            value,
          })),
        },
      ],
    });
    const read = charms('NAZAR', 'KALP');
    const laidOut: OrderSave = {
      ...read,
      lines: [
        {
          ...read.lines[0],
          choices: [
            ...[...read.lines[0].choices!].reverse(),
            { field: 'ChainType', option: 'Zincir Çeşidi', value: null },
          ],
        },
      ],
    };

    expect(changesWhatIkasOwns(read, laidOut)).toBe(false);
    expect(changesWhatIkasOwns(read, charms('NAZAR', 'AY'))).toBe(true);
    expect(changesWhatIkasOwns(read, charms('KALP', 'NAZAR'))).toBe(true);
  });

  it('is true for a piece changed, added or removed', () => {
    const [piece] = saved.lines;
    expect(
      changesWhatIkasOwns(saved, {
        ...saved,
        lines: [
          {
            ...piece,
            choices: [
              { field: 'ChainType', option: 'Zincir Uzunluğu', value: '50 cm' },
              { field: 'Plating', option: null, value: 'GOLD' },
            ],
          },
        ],
      }),
    ).toBe(true);
    expect(changesWhatIkasOwns(saved, { ...saved, lines: [piece, { ...piece, id: null }] })).toBe(
      true,
    );
    expect(changesWhatIkasOwns(saved, { ...saved, lines: [] })).toBe(true);
  });
});

describe('productChanged', () => {
  interface Piece {
    id: number | null;
    quantity: number | null;
    unitPrice: number | null;
    personalization: string;
    fontByImage: boolean;
    plating: string;
  }
  const held: Piece = {
    id: 7,
    quantity: 2,
    unitPrice: 1859,
    personalization: 'Ayşe',
    fontByImage: true,
    plating: 'GOLD',
  };
  const fresh: Piece = {
    id: null,
    quantity: 1,
    unitPrice: 990,
    personalization: '',
    fontByImage: false,
    plating: '',
  };

  // The price is the new product's, on a web order too: its pieces have a price box like any other's.
  it('keeps the piece, its count and what is written on it; the choices and the price are the new product’s', () =>
    expect(productChanged(held, fresh)).toEqual({
      id: 7,
      quantity: 2,
      unitPrice: 990,
      personalization: 'Ayşe',
      fontByImage: true,
      plating: '',
    }));
});

describe('piecesSum', () => {
  it('is the sum of count times price, to the kuruş', () => {
    expect(
      piecesSum([
        { quantity: 2, unitPrice: 25 },
        { quantity: 1, unitPrice: 20.5 },
      ]),
    ).toBe(70.5);
    // 3 × 0,10 is 0.30000000000000004 as a float.
    expect(piecesSum([{ quantity: 3, unitPrice: 0.1 }])).toBe(0.3);
  });

  it('counts a blank count or price as nothing', () =>
    expect(
      piecesSum([
        { quantity: null, unitPrice: 25 },
        { quantity: 1, unitPrice: null },
      ]),
    ).toBe(0));
});

describe('amountLeftBehind', () => {
  // The web shop's figure carries its discount (1.376,55 for pieces that come to 1.400), so it never follows the pieces.
  const read = {
    total: 1376.55,
    lines: [
      { quantity: 1, unitPrice: 1000 },
      { quantity: 2, unitPrice: 200 },
    ],
  };

  it('is false for the order as it was read', () =>
    expect(amountLeftBehind(read, structuredClone(read))).toBe(false));

  it('is true once the pieces come to something else and the amount is still the web shop’s figure', () => {
    expect(
      amountLeftBehind(read, { ...read, lines: [{ quantity: 1, unitPrice: 1200 }, read.lines[1]] }),
    ).toBe(true);
    expect(amountLeftBehind(read, { ...read, lines: [...read.lines, { quantity: 1, unitPrice: 14 }] })).toBe(
      true,
    );
    expect(amountLeftBehind(read, { ...read, lines: [read.lines[0]] })).toBe(true);
  });

  it('is false once the tenant has set the amount too', () =>
    expect(
      amountLeftBehind(read, { total: 1500, lines: [{ quantity: 1, unitPrice: 1200 }, read.lines[1]] }),
    ).toBe(false));

  it('is false while the pieces are the same, whatever else changed', () =>
    expect(amountLeftBehind(read, { ...read, total: 1500 })).toBe(false));
});
