import type { SettlementUnit } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import { describe, expect, it } from 'vitest';
import {
  balanceDirection,
  balanceToneClass,
  byEarningUnit,
  compareEarningUnits,
  fineMetalUnit,
  formatEarning,
  formatFine,
  formatMoney,
  roundAwayFromZero,
  signToneClass,
} from './money';

/**
 * The one spelling of a profit, and the rounding every has figure shares with the backend.
 *
 * <p>en-US because only this locale's data is registered in the test environment; the key comes
 * back verbatim so a test asserts on the unit's key rather than on a translation.</p>
 */
const t = ((key: string) => key) as TranslateFn;

describe('formatEarning', () => {
  it('signs a gain and names its metal', () => {
    expect(formatEarning(0.054, 'PureGoldGram', 'en-US', t)).toBe('+0.05 fineUnit.PureGoldGram');
    expect(formatEarning(5, 'PureSilverGram', 'en-US', t)).toBe('+5.00 fineUnit.PureSilverGram');
  });

  it('keeps a loss negative and a nought unsigned', () => {
    expect(formatEarning(-0.132, 'PureGoldGram', 'en-US', t)).toBe('-0.13 fineUnit.PureGoldGram');
    expect(formatEarning(0, 'PureGoldGram', 'en-US', t)).toBe('0.00 fineUnit.PureGoldGram');
  });

  it('prints money in its own currency', () => {
    expect(formatEarning(100, 'EUR', 'en-US', t)).toBe(`+${formatMoney(100, 'en-US', 'EUR')}`);
    expect(formatEarning(-50, 'TRY', 'en-US', t)).toBe(formatMoney(-50, 'en-US', 'TRY'));
  });

  it('signs and colours what it prints, so a figure under the printed precision is a nought', () => {
    // The ledger holds has at three decimals: a fiş can earn −0,001 or +0,003, and both print 0,00.
    expect(formatEarning(0.003, 'PureGoldGram', 'en-US', t)).toBe('0.00 fineUnit.PureGoldGram');
    expect(formatEarning(-0.001, 'PureGoldGram', 'en-US', t)).toBe('0.00 fineUnit.PureGoldGram');
    expect(formatEarning(-0.003, 'TRY', 'en-US', t)).toBe(formatMoney(0, 'en-US', 'TRY'));
    expect(signToneClass(0.003)).toBe('text-muted-color');
    expect(signToneClass(-0.001)).toBe('text-muted-color');

    // Half a centigram is the first figure that prints, and it keeps its sign and its colour.
    expect(formatEarning(0.005, 'PureGoldGram', 'en-US', t)).toBe('+0.01 fineUnit.PureGoldGram');
    expect(signToneClass(0.005)).toBe('text-accent-success');
    expect(formatEarning(-0.005, 'PureGoldGram', 'en-US', t)).toBe('-0.01 fineUnit.PureGoldGram');
    expect(signToneClass(-0.005)).toBe('text-accent-error');
  });
});

describe('formatFine', () => {
  it('writes two decimals, whatever third one the ledger holds', () => {
    expect(formatFine(1.7, 'PureGoldGram', 'en-US', t)).toBe('1.70 fineUnit.PureGoldGram');
    expect(formatFine(1.714, 'PureGoldGram', 'en-US', t)).toBe('1.71 fineUnit.PureGoldGram');
    expect(formatFine(1.719, 'PureGoldGram', 'en-US', t)).toBe('1.72 fineUnit.PureGoldGram');
  });
});

describe('fineMetalUnit', () => {
  it('writes each register in its own unit, never the other', () => {
    expect(fineMetalUnit('Gold')).toBe('PureGoldGram');
    expect(fineMetalUnit('Silver')).toBe('PureSilverGram');
  });
});

describe('compareEarningUnits', () => {
  it('reads the two metals first, then euro, dollar and lira', () => {
    const units: SettlementUnit[] = ['TRY', 'USD', 'PureSilverGram', 'EUR', 'PureGoldGram'];

    expect([...units].sort(compareEarningUnits)).toEqual([
      'PureGoldGram',
      'PureSilverGram',
      'EUR',
      'USD',
      'TRY',
    ]);
  });
});

describe('byEarningUnit', () => {
  it('draws one line per unit, the two metals first, and leaves each line as it was', () => {
    const profits = [
      { unit: 'TRY', amount: 300, documentCount: 1 },
      { unit: 'EUR', amount: 100, documentCount: 1 },
      { unit: 'PureSilverGram', amount: 5, documentCount: 1 },
      { unit: 'PureGoldGram', amount: 0.073, documentCount: 2 },
    ] as const;

    const lines = byEarningUnit(profits);

    expect(lines.map((line) => line.unit)).toEqual([
      'PureGoldGram',
      'PureSilverGram',
      'EUR',
      'TRY',
    ]);
    // Each line still counts the fişler that earned in its own unit.
    expect(lines.map((line) => line.documentCount)).toEqual([2, 1, 1, 1]);
    // And the caller's own list is not re-ordered under it.
    expect(profits[0].unit).toBe('TRY');
  });
});

describe('roundAwayFromZero', () => {
  it('rounds a half away from zero on both sides, as the backend does', () => {
    expect(roundAwayFromZero(2.345, 2)).toBe(2.35);
    expect(roundAwayFromZero(-2.345, 2)).toBe(-2.35);
    expect(roundAwayFromZero(0.0545, 3)).toBe(0.055);
    expect(roundAwayFromZero(-0.0545, 3)).toBe(-0.055);
  });

  it('removes the binary residue a sum of has figures leaves behind', () => {
    expect(roundAwayFromZero(1.482 + 0.286, 3)).toBe(1.768);
  });

  it('rounds the half a product lands on, not the double just under it', () => {
    // 1.007 × 0,975 is 981.8249999999999 in a double and 981,825 in the backend's decimal.
    expect(roundAwayFromZero(1007 * (1 - 2.5 / 100), 2)).toBe(981.83);
    // 5,50 g × 5.900,03 is 32450.164999999997 in a double and 32.450,165 in decimal.
    expect(roundAwayFromZero(5.5 * 5900.03, 2)).toBe(32_450.17);
    expect(roundAwayFromZero(-(5.5 * 5900.03), 2)).toBe(-32_450.17);
  });
});

/** One sign, read twice: the words a balance is given and the colour it is drawn in must not part. */
describe('balanceDirection', () => {
  it('reads a positive balance as the other side’s debt to the tenant — the red one', () => {
    expect(balanceDirection(300)).toBe('owedToUs');
    expect(balanceToneClass(300)).toBe('text-accent-error');
  });

  it('reads a negative balance as what the tenant owes — the green one', () => {
    expect(balanceDirection(-0.01)).toBe('owedByUs');
    expect(balanceToneClass(-0.01)).toBe('text-accent-success');
  });
});
