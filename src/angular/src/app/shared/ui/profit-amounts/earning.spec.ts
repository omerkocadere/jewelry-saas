import { describe, expect, it } from 'vitest';
import { readDocumentEarning, readEarning } from './earning';

const profits = [
  { unit: 'EUR' as const, amount: 100 },
  { unit: 'TRY' as const, amount: 300 },
];

describe('readEarning', () => {
  it('withholds what the server withheld, and says nothing about it', () => {
    expect(readEarning({ isCancelled: false, isProfitUncomputed: null, profits: [] })).toBeNull();
  });

  it('reads a transaction that is not a fiş as nothing to print', () => {
    // A transfer on a drawer's history earns nothing; both fields arrive null, even when it went back.
    expect(readEarning({ isCancelled: true, isProfitUncomputed: null, profits: null })).toBeNull();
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
    expect(readEarning({ isCancelled: true, isProfitUncomputed: false, profits })).toBeNull();
    expect(readEarning({ isCancelled: true, isProfitUncomputed: true, profits: [] })).toBeNull();
  });

  it('tells a seller nothing about the profit of a cancelled fiş either', () => {
    expect(readEarning({ isCancelled: true, isProfitUncomputed: null, profits: [] })).toBeNull();
  });
});

describe('readDocumentEarning', () => {
  it('reads a cancelled fiş by its status', () => {
    expect(
      readDocumentEarning({ status: 'Cancelled', isProfitUncomputed: false, profits }),
    ).toBeNull();
    expect(
      readDocumentEarning({ status: 'Completed', isProfitUncomputed: false, profits }),
    ).toEqual({ state: 'computed', profits });
    expect(
      readDocumentEarning({ status: 'Cancelled', isProfitUncomputed: null, profits: [] }),
    ).toBeNull();
  });
});
