import { describe, expect, it } from 'vitest';
import { readDocumentEarning, readEarning, shownEarning } from './earning';

const profits = [
  { unit: 'EUR' as const, amount: 100 },
  { unit: 'TRY' as const, amount: 300 },
];

describe('readEarning', () => {
  it('withholds what the server withheld, and says nothing about it', () => {
    expect(readEarning({ isCancelled: false, isProfitUncomputed: null, profits: [] })).toEqual({
      state: 'withheld',
    });
  });

  it('reads a transaction that is not a fiş as nothing to print', () => {
    // A transfer on a drawer's history earns nothing; both fields arrive null, even when it went back.
    expect(readEarning({ isCancelled: true, isProfitUncomputed: null, profits: null })).toEqual({
      state: 'withheld',
    });
  });

  it('says a profit was not worked out rather than printing none', () => {
    expect(readEarning({ isCancelled: false, isProfitUncomputed: true, profits: [] })).toEqual({
      state: 'uncomputed',
    });
  });

  it('carries one figure per unit otherwise', () => {
    expect(readEarning({ isCancelled: false, isProfitUncomputed: false, profits })).toEqual({
      state: 'computed',
      profits,
    });
  });

  it('prints no profit for a cancelled fiş, even though the document still holds one', () => {
    // SaleDocument.Cancel keeps the stored profit; the reports count completed fişler only.
    expect(readEarning({ isCancelled: true, isProfitUncomputed: false, profits })).toEqual({
      state: 'cancelled',
    });
    expect(readEarning({ isCancelled: true, isProfitUncomputed: true, profits: [] })).toEqual({
      state: 'cancelled',
    });
  });

  it('tells a seller nothing about the profit of a cancelled fiş either', () => {
    expect(readEarning({ isCancelled: true, isProfitUncomputed: null, profits: [] })).toEqual({
      state: 'withheld',
    });
  });
});

describe('readDocumentEarning', () => {
  it('reads a cancelled fiş by its status', () => {
    expect(
      readDocumentEarning({ status: 'Cancelled', isProfitUncomputed: false, profits }),
    ).toEqual({ state: 'cancelled' });
    expect(
      readDocumentEarning({ status: 'Completed', isProfitUncomputed: false, profits }),
    ).toEqual({ state: 'computed', profits });
    expect(
      readDocumentEarning({ status: 'Cancelled', isProfitUncomputed: null, profits: [] }),
    ).toEqual({ state: 'withheld' });
  });
});

describe('shownEarning', () => {
  it('draws a block for a figure or for "not worked out", and for nothing else', () => {
    expect(shownEarning({ state: 'computed', profits })).toEqual({ state: 'computed', profits });
    expect(shownEarning({ state: 'uncomputed' })).toEqual({ state: 'uncomputed' });
    expect(shownEarning({ state: 'cancelled' })).toBeNull();
    expect(shownEarning({ state: 'withheld' })).toBeNull();
  });
});
