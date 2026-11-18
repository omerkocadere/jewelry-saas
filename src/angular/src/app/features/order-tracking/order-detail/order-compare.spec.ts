import type {
  TrackedOrderDetailDto,
  TrackedOrderLineDto,
  TrackedOrderListItemDto,
} from '@core/api/models';
import { describe, expect, it } from 'vitest';
import { COMPARE_ROWS, differences } from './order-compare';

const piece = (over: Partial<TrackedOrderLineDto> = {}): TrackedOrderLineDto =>
  ({
    id: 1,
    productName: 'İsim kolye',
    quantity: 1,
    personalization: null,
    choices: [],
    fontByImage: false,
    ...over,
  }) as TrackedOrderLineDto;

const order = (
  over: Partial<TrackedOrderListItemDto> = {},
  rest: Partial<TrackedOrderDetailDto> = {},
): TrackedOrderDetailDto =>
  ({
    order: {
      id: 1,
      number: 1006,
      status: 'Open',
      orderedAt: '2026-10-21T09:00:00Z',
      customerName: 'Ayşe Yılmaz',
      phone: '0532 111 22 33',
      city: 'İstanbul',
      district: 'Kadıköy',
      total: 1500,
      paymentMethod: 'CashOnDelivery',
      paymentStatus: null,
      note: null,
      paymentNote: null,
      giftNote: null,
      trackingNumber: null,
      lines: [piece()],
      ...over,
    },
    addressLine: 'Moda Cad. 5',
    customerNote: null,
    carrier: null,
    ...rest,
  }) as TrackedOrderDetailDto;

/** The rows that differ in one column, by name. */
const marked = (marks: ReturnType<typeof differences>, column: number) =>
  COMPARE_ROWS.filter((row) => marks[row][column]);

describe('differences', () => {
  it('never marks the current order, which is what the others are read against', () => {
    const marks = differences([order(), order({ customerName: 'Başka' })]);

    expect(marked(marks, 0)).toEqual([]);
    expect(marked(marks, 1)).toEqual(['customer']);
  });

  // The same words typed twice are the same: spaces around them and letter case do not make a difference — Turkish
  // case included, where "İ" is the capital of "i".
  it('reads text trimmed and case-insensitive', () => {
    const marks = differences([
      order(),
      order({ customerName: '  AYŞE YILMAZ ', city: 'istanbul', note: null }),
      order({ customerName: 'Ayşe Yılmaz', note: 'Kargo öncesi görsel' }),
    ]);

    expect(marked(marks, 1)).toEqual([]);
    expect(marked(marks, 2)).toEqual(['notes']);
  });

  // Folded as the duplicate rule folds a customer (the server's `OrderSearchText.Compact`): typed without the Turkish
  // letters — "ALI", "ISTANBUL" — it is the same name and the same city.
  it('reads text without its marks and with ı, I and İ as one letter, as the duplicate rule does', () => {
    const marks = differences([
      order(),
      order({ customerName: 'ALI YILMAZ', city: 'ISTANBUL' }),
      order({ customerName: 'Ayse Yilmaz', city: 'istanbul', district: 'KADIKOY' }),
    ]);
    const named = differences([
      order({ customerName: 'Ali Yılmaz' }),
      order({ customerName: 'ALI YILMAZ' }),
    ]);

    expect(named.customer).toEqual([false, false]);
    expect(marks.address).toEqual([false, false, false]);
    expect(marks.customer).toEqual([false, true, false]);
  });

  // An order is placed on a day: two placed on the same tenant day at different hours are not marked, the next day is.
  it('compares the day an order was placed on, in the tenant’s zone', () => {
    const marks = differences([
      order({ orderedAt: '2026-10-21T22:30:00Z' }),
      order({ orderedAt: '2026-10-21T21:30:00Z' }),
      order({ orderedAt: '2026-10-20T20:00:00Z' }),
    ]);

    expect(marks.orderedAt).toEqual([false, false, true]);
  });

  it('reads a phone by its digits alone', () => {
    expect(differences([order(), order({ phone: '05321112233' })]).phone).toEqual([false, false]);
  });

  // The pieces are compared as a set — the order they were typed in is no difference — each by its name and every
  // attribute that is set.
  it('compares the pieces as a sorted list of name and attributes', () => {
    const ring = piece({
      id: 2,
      productName: 'Yüzük',
      choices: [{ field: 'Size', option: 'Yüzük Ölçüsü', value: '14' }],
    });
    const marks = differences([
      order({ lines: [piece(), ring] }),
      order({ lines: [{ ...ring, id: 9 }, piece({ id: 8 })] }),
      order({
        lines: [
          piece(),
          { ...ring, choices: [{ field: 'Size', option: 'Yüzük Ölçüsü', value: '16' }] },
        ],
      }),
      order({ lines: [piece({ personalization: 'Ali' }), ring] }),
      order({ lines: [piece(), ring, piece({ id: 3 })] }),
      order({ lines: [piece({ fontByImage: true }), ring] }),
      order({
        lines: [piece({ choices: [{ field: 'Ignored', option: 'Renk', value: 'Rose' }] }), ring],
      }),
    ]);

    expect(marks.products).toEqual([false, false, true, true, true, true, true]);
  });

  it('marks every row an order differs in: address, payment, the notes and the parcel', () => {
    const marks = differences([
      order(),
      order(
        {
          district: 'Üsküdar',
          total: 1600,
          paymentStatus: 'Received',
          giftNote: 'İyi ki doğdun',
          trackingNumber: '123',
          status: 'Shipped',
        },
        { customerNote: 'Kapıya bırakın' },
      ),
    ]);

    expect(marked(marks, 1)).toEqual([
      'status',
      'address',
      'total',
      'payment',
      'giftNote',
      'customerNote',
      'shipping',
    ]);
  });
});
