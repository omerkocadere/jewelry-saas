import type { TrackedOrderDetailDto, TrackedOrderLineDto } from '@core/api/models';
import { phoneDigits } from '@shared/phone';
import { tenantDayOf } from '@shared/utils/date-range';
import { setAttributes } from '../order-labels';

/**
 * The rows of "Mükerrer siparişleri karşılaştır", top to bottom: the facts a tenant reads to tell one purchase taken twice
 * from two purchases.
 */
export const COMPARE_ROWS = [
  'orderedAt',
  'status',
  'customer',
  'phone',
  'address',
  'products',
  'total',
  'payment',
  'notes',
  'giftNote',
  'customerNote',
  'shipping',
] as const;

export type CompareRow = (typeof COMPARE_ROWS)[number];

/** Per row, whether each order's value differs from the first order's — the first, the order on screen, never does. */
export type CompareMarks = Record<CompareRow, boolean[]>;

/**
 * Which cells of the comparison differ from the order on screen (`orders[0]`), row by row.
 *
 * <p>Read as the tenant reads them: text trimmed, case-insensitive and without its marks, as the duplicate rule reads a
 * customer ("ALI" is "Ali", "ISTANBUL" is "İstanbul"); the day an order was
 * placed in the tenant's zone, not its minute — two orders of one purchase are never placed at the same instant; a phone
 * by its digits; the pieces as a set, each its name with every attribute that is set, so the order they were typed in
 * is no difference.</p>
 */
export function differences(orders: readonly TrackedOrderDetailDto[]): CompareMarks {
  const [current] = orders;
  return Object.fromEntries(
    COMPARE_ROWS.map((row) => {
      const reference = current ? comparable(row, current) : '';
      return [row, orders.map((order, i) => i > 0 && comparable(row, order) !== reference)];
    }),
  ) as CompareMarks;
}

/** One row's value of one order, as it is compared. */
function comparable(row: CompareRow, d: TrackedOrderDetailDto): string {
  const o = d.order;
  switch (row) {
    case 'orderedAt':
      return tenantDayOf(o.orderedAt);
    case 'status':
      return o.status;
    case 'customer':
      return text(o.customerName);
    case 'phone':
      return phoneDigits(o.phone) ?? '';
    case 'address':
      return [o.city, o.district, d.addressLine].map(text).join('\n');
    case 'products':
      return o.lines.map(piece).sort().join('\n');
    case 'total':
      return o.total.toFixed(2);
    case 'payment':
      return [o.paymentMethod, o.paymentStatus].map(text).join('\n');
    case 'notes':
      return [o.note, o.paymentNote].map(text).join('\n');
    case 'giftNote':
      return text(o.giftNote);
    case 'customerNote':
      return text(d.customerNote);
    case 'shipping':
      return [d.carrier, o.trackingNumber].map(text).join('\n');
  }
}

/**
 * A piece: its name, how many, the letters, "görsele göre punta" and every attribute that is set ({@link setAttributes},
 * the drawer's own list), each named so two cannot trade places.
 */
function piece(line: TrackedOrderLineDto): string {
  return [
    line.productName,
    `x${line.quantity}`,
    `personalization=${line.personalization ?? ''}`,
    `fontByImage=${line.fontByImage}`,
    ...setAttributes(line).map(
      (attribute) =>
        `${'field' in attribute ? attribute.field : attribute.name}=${attribute.value}`,
    ),
  ]
    .map(text)
    .join('|');
}

/**
 * Folded as the duplicate rule folds a customer (the server's `OrderSearchText.Compact`), so a name typed without its
 * Turkish letters is the same name: marks dropped (ş → s, ö → o, İ → I), ı → i, lower case, and inner runs of space made
 * one.
 */
function text(value: string | null | undefined): string {
  return (value ?? '')
    .normalize('NFD')
    .replace(/\p{M}/gu, '')
    .replace(/ı/g, 'i')
    .toLowerCase()
    .trim()
    .replace(/\s+/g, ' ');
}
