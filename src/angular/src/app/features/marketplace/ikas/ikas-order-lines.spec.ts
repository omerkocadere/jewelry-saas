import type { IkasOrderLineDto } from '@core/api/models';
import { describe, expect, it } from 'vitest';
import { lineAmount } from './ikas-order-lines';

const line = (quantity: number, listPrice: number, salePrice: number | null): IkasOrderLineDto => ({
  id: 'l',
  name: 'Kolye',
  sku: null,
  quantity,
  listPrice,
  salePrice,
  taxRate: 20,
});

describe('lineAmount', () => {
  it('adds up to the order subtotal ikas reports, before the order-level discounts — never after them', () => {
    // Order #3938 as ikas sent it: subtotal 3198, then a 319.80 discount and 309.98 of instalment interest to
    // 3188.18. ikas's `finalPrice` (946.09, 696.85, 1545.24) already carries each line's share of both, so
    // drawing it and then the adjustments counted them twice.
    const lines = [line(1, 1049, 949), line(1, 799, 699), line(1, 1650, 1550)];

    expect(lines.map(lineAmount).reduce((a, b) => a + b, 0)).toBe(3198);
  });

  it('charges the discounted unit price where there is one, the list price where there is not', () => {
    expect(lineAmount(line(1, 1299, 1199))).toBe(1199);
    expect(lineAmount(line(1, 850, null))).toBe(850);
  });

  it('counts every piece on the line', () => {
    expect(lineAmount(line(2, 1000, 900))).toBe(1800);
  });
});
