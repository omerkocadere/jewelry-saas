import { describe, expect, it } from 'vitest';
import type { ValuableRef } from '@shared/valuables/valuable';
import { valuableFromKey, valuableKey } from './valuable-key';

const cash: ValuableRef = { kind: 'Cash', currency: 'USD', purity: null, goldCoinId: null };
const coin: ValuableRef = { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 5 };
const scrap: ValuableRef = { kind: 'ScrapGold', currency: null, purity: '22K', goldCoinId: null };
const bar: ValuableRef = { kind: 'GoldBar', currency: null, purity: '24K', goldCoinId: null };
const silver: ValuableRef = { kind: 'SilverBar', currency: null, purity: '999', goldCoinId: null };

describe('valuableKey — one value per valuable, the kind and its one detail together', () => {
  it.each([
    [cash, 'Cash:USD'],
    [coin, 'GoldCoin:5'],
    [scrap, 'ScrapGold:22K'],
    [bar, 'GoldBar:24K'],
    [silver, 'SilverBar:999'],
  ])('keys %o as %s', (ref, key) => {
    expect(valuableKey(ref)).toBe(key);
  });

  it('comes back as the valuable it was made from, with nothing the kind does not carry', () => {
    for (const ref of [cash, coin, scrap, bar, silver]) {
      expect(valuableFromKey(valuableKey(ref))).toEqual(ref);
    }
  });

  it('keeps 22K scrap and 22K bar apart — the same karat, two different valuables', () => {
    const scrap22 = valuableKey({ ...scrap, purity: '22K' });
    const bar22 = valuableKey({ ...bar, purity: '22K' });

    expect(scrap22).not.toBe(bar22);
  });
});
