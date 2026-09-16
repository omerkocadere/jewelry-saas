import { describe, expect, it } from 'vitest';
import { badgeOf, readEarning, readSale } from './sale-reading';

/**
 * The figure the fiş card leads with, and the four things it can say.
 *
 * <p>The first two cases are the whole reason this exists: a sale and a purchase have identical
 * money totals, so the card that printed them told a jeweler nothing about which had happened.</p>
 */
describe('readSale', () => {
  it('a ring leaving reads as metal out', () => {
    // 2026-00001: 4,626 has walked out of the shop for ₺42.000.
    expect(readSale(0, 4.626)).toEqual({ direction: 'out', net: -4.626 });
  });

  it('a hurda arriving reads as metal in', () => {
    // 2026-00002: ₺60.000 paid, 9,950 has into the drawer. Same money shape as the sale above.
    expect(readSale(9.95, 0)).toEqual({ direction: 'in', net: 9.95 });
  });

  it('metal both ways that balances is a swap, not a cash fiş', () => {
    // The customer's old chain against a new one. Metal moved; the shop is no heavier.
    expect(readSale(4.626, 4.626)).toEqual({ direction: 'even', net: 0 });
  });

  it('a fiş with no metal at all says so instead of claiming a balance', () => {
    // A collection against a cari balance. "Denk" would say two amounts cancelled; none existed.
    expect(readSale(0, 0)).toEqual({ direction: 'cash', net: 0 });
  });

  it('does not turn float residue into a direction', () => {
    // 0,1 + 0,2 is 0,30000000000000004 in a double, so a swap of those halves subtracts to 5,5e-17.
    // Unfloored, the card leads with "+0,000 Has" — a gain of none where the answer is a swap.
    const swap = 0.1 + 0.2;

    expect(readSale(swap, 0.3)).toEqual({ direction: 'even', net: 0 });
  });

  it('keeps a real milligram, which is a figure the ledger stores', () => {
    // Three decimals is the backend's precision for computed fine grams, not a rounding artefact.
    expect(readSale(0.001, 0).direction).toBe('in');
    expect(readSale(0, 0.001).direction).toBe('out');
  });
});

describe('badgeOf', () => {
  it('reads a gold fiş by which way the gold went', () => {
    expect(badgeOf({ kind: 'Gold', pureGoldIn: 0, pureGoldOut: 4.626 })).toBe('out');
    expect(badgeOf({ kind: 'Gold', pureGoldIn: 0, pureGoldOut: 0 })).toBe('cash');
  });

  it('names a silver fiş and a fixed-cost fiş instead of calling them cash', () => {
    // A silver bracelet sold for lira moves no gold, and "Para" beside a has gümüş profit is wrong.
    expect(badgeOf({ kind: 'Silver', pureGoldIn: 0, pureGoldOut: 0 })).toBe('silver');
    expect(badgeOf({ kind: 'FixedCost', pureGoldIn: 0, pureGoldOut: 0 })).toBe('fixedCost');
  });
});

describe('readEarning', () => {
  it('withholds what the server withheld, and says nothing about it', () => {
    expect(readEarning({ isProfitUncomputed: null, profits: [] })).toEqual({ state: 'withheld' });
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
