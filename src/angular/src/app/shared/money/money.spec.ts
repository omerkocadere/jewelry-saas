import type { SettlementUnit } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import { describe, expect, it } from 'vitest';
import {
  compareEarningUnits,
  fineMetalUnit,
  formatEarning,
  formatFine,
  formatMoney,
  roundAwayFromZero,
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
});
