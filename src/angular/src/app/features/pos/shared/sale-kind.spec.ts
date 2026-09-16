import { ValuableKind } from '@core/api/models';
import { describe, expect, it } from 'vitest';
import { fitsKind, kindOfProduct, kindOfValuable } from './sale-kind';

/**
 * The counter's copy of `SaleKinds`: every line forces a kind or fits any, and a basket takes a line
 * only when the two agree.
 */
describe('kindOfProduct', () => {
  it('reads a piece by its pricing and its metal', () => {
    expect(kindOfProduct('GramBased', 'Gold')).toBe('Gold');
    expect(kindOfProduct('GramBased', 'Silver')).toBe('Silver');
    // A watch has no metal on its card, and a fixed-cost piece with one is still fixed-cost.
    expect(kindOfProduct('FixedCost', null)).toBe('FixedCost');
    expect(kindOfProduct('FixedCost', 'Gold')).toBe('FixedCost');
  });

  it('lets a gram-based piece with no metal through, as the server does', () => {
    expect(kindOfProduct('GramBased', null)).toBeNull();
  });
});

describe('kindOfValuable', () => {
  it.each([
    ['GoldCoin', 'Gold'],
    ['ScrapGold', 'Gold'],
    ['GoldBar', 'Gold'],
    ['SilverBar', 'Silver'],
    ['Cash', null],
  ] as const)('%s forces %s', (kind, expected) => {
    expect(kindOfValuable(kind)).toBe(expected);
  });

  it('covers every valuable the enum declares', () => {
    for (const kind of Object.values(ValuableKind)) {
      expect(kindOfValuable(kind)).not.toBeUndefined();
    }
  });
});

describe('fitsKind', () => {
  it('takes anything into a basket that has no kind yet, and money into any basket', () => {
    expect(fitsKind(null, 'Silver')).toBe(true);
    expect(fitsKind('FixedCost', null)).toBe(true);
  });

  it('takes a line of the same kind', () => {
    expect(fitsKind('Gold', 'Gold')).toBe(true);
  });

  it.each([
    ['Gold', 'Silver'],
    ['Silver', 'Gold'],
    ['Gold', 'FixedCost'],
    ['FixedCost', 'Gold'],
    ['FixedCost', 'Silver'],
  ] as const)('refuses a %s basket a %s line', (current, incoming) => {
    expect(fitsKind(current, incoming)).toBe(false);
  });
});
