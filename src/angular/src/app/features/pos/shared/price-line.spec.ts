import { describe, expect, it } from 'vitest';
import { priceLine } from './sale-draft';

/**
 * The counter screen's half of the pricing rule.
 *
 * <p>These figures are asserted twice on purpose: once here and once in the backend's
 * `LinePricingTests`, against the same numbers. The basket prints its answer a second before the fiş
 * writes its own, so the two halves drifting apart is not an abstract risk — it is a seller watching
 * "kalan 0,01" refuse a sale that is paid in full.</p>
 */
describe('priceLine', () => {
  it('multiplies a unit price out to the line', () => {
    // "Gramını 3.850'den" — the ordinary way, and the one that never lost anything.
    expect(priceLine('PerUnit', 2.6, 3850)).toEqual({
      quantity: 2.6,
      unitPrice: 3850,
      amount: 10_010,
    });
  });

  it('keeps a price agreed for the whole lot', () => {
    // The bug this basis exists for: derived through a two-decimal rate, 10.000 came back as 9.999,99.
    expect(priceLine('Lot', 2.6, 10_000)).toEqual({
      quantity: 2.6,
      unitPrice: 3846.1538,
      amount: 10_000,
    });
  });

  it('lets a lot rate be an explanation rather than a factor', () => {
    // "Bu 10.301 liraya 250 dolar": 10.301 × 0,0243 is 250,31, and the line is still 250. The rate is
    // printed to explain the total, never to reconstitute it.
    const pricing = priceLine('Lot', 10_301, 250);

    expect(pricing.unitPrice).toBe(0.0243);
    expect(round2(pricing.unitPrice * pricing.quantity)).not.toBe(pricing.amount);
  });

  it('keeps a lot smaller than one unit', () => {
    // Under a gram the rounding runs the other way: 384,62 over 0,10 g is 3.846,20, not 3.846,1538.
    expect(priceLine('Lot', 0.1, 384.62)).toEqual({
      quantity: 0.1,
      unitPrice: 3846.2,
      amount: 384.62,
    });
  });

  it('rounds half a kuruş away from zero, like the ledger', () => {
    // A unit price keeps four places, so 0,125 stands; the line's 0,375 is the half kuruş.
    expect(priceLine('PerUnit', 3, 0.125)).toEqual({ quantity: 3, unitPrice: 0.125, amount: 0.38 });
  });

  it('rounds the half kuruş a gram line lands on, not the double just under it', () => {
    // 5,50 g × 5.900,03 is 32.450,165 in decimal and 32450.164999999997 in a double.
    expect(priceLine('PerUnit', 5.5, 5900.03)).toEqual({
      quantity: 5.5,
      unitPrice: 5900.03,
      amount: 32_450.17,
    });
  });

  it('keeps a kur to four decimals', () => {
    // A lira priced in dollars. At two decimals it was 0,02, and 10.000 ₺ went on the fiş as $200.
    expect(priceLine('PerUnit', 10_000, 0.024301)).toEqual({
      quantity: 10_000,
      unitPrice: 0.0243,
      amount: 243,
    });
  });
});

function round2(value: number): number {
  return Math.round(value * 100) / 100;
}
