import { describe, expect, it } from 'vitest';
import { readEarning } from './earning';

describe('readEarning', () => {
  it('withholds what the server withheld, and says nothing about it', () => {
    expect(readEarning({ isProfitUncomputed: null, profits: [] })).toEqual({ state: 'withheld' });
  });

  it('reads a transaction that is not a fiş as nothing to print', () => {
    // A transfer on a drawer's history earns nothing; both fields arrive null.
    expect(readEarning({ isProfitUncomputed: null, profits: null })).toEqual({ state: 'withheld' });
  });

  it('says a profit was not worked out rather than printing none', () => {
    expect(readEarning({ isProfitUncomputed: true, profits: [] })).toEqual({ state: 'uncomputed' });
  });

  it('carries one figure per unit otherwise', () => {
    const profits = [
      { unit: 'EUR' as const, amount: 100 },
      { unit: 'TRY' as const, amount: 300 },
    ];

    expect(readEarning({ isProfitUncomputed: false, profits })).toEqual({
      state: 'computed',
      profits,
    });
  });
});
