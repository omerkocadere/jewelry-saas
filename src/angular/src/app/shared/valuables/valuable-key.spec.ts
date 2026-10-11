import { describe, expect, it } from 'vitest';
import type { ValuableRef } from './valuable';
import { valuableKey } from './valuable-key';

const cash: ValuableRef = { kind: 'Cash', currency: 'USD', purity: null, goldCoinId: null };
const coin: ValuableRef = { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 5 };
const gold22: ValuableRef = { kind: 'Gold', currency: null, purity: '22K', goldCoinId: null };
const gold24: ValuableRef = { kind: 'Gold', currency: null, purity: '24K', goldCoinId: null };
const silver: ValuableRef = { kind: 'SilverBar', currency: null, purity: '999', goldCoinId: null };

describe('valuableKey — one value per valuable, the kind and its one detail together', () => {
  it.each([
    [cash, 'Cash:USD'],
    [coin, 'GoldCoin:5'],
    [gold22, 'Gold:22K'],
    [gold24, 'Gold:24K'],
    [silver, 'SilverBar:999'],
  ])('keys %o as %s', (ref, key) => {
    expect(valuableKey(ref)).toBe(key);
  });

  it('keeps one karat of gold apart from another — and from jewellery of the same karat', () => {
    const jewelry22 = valuableKey({ ...gold22, kind: 'GoldJewelry' });

    expect(valuableKey(gold22)).not.toBe(valuableKey(gold24));
    expect(valuableKey(gold22)).not.toBe(jewelry22);
  });
});
