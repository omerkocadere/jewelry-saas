import type { TranslateFn } from '@core/i18n';
import { describe, expect, it } from 'vitest';
import { badgeOf, counterpartyLabelOf, directionOf } from './sale-reading';

/**
 * The figure the fiş card leads with, and the four things it can say.
 *
 * <p>The first two cases are the whole reason this exists: a sale and a purchase have identical
 * money totals, so the card that printed them told a jeweler nothing about which had happened.</p>
 */
describe('directionOf', () => {
  it('a ring leaving reads as metal out', () => {
    // 2026-00001: 4,626 has walked out of the shop for ₺42.000.
    expect(directionOf(0, 4.626)).toBe('out');
  });

  it('a hurda arriving reads as metal in', () => {
    // 2026-00002: ₺60.000 paid, 9,950 has into the drawer. Same money shape as the sale above.
    expect(directionOf(9.95, 0)).toBe('in');
  });

  it('metal both ways that balances is a swap, not a cash fiş', () => {
    // The customer's old chain against a new one. Metal moved; the shop is no heavier.
    expect(directionOf(4.626, 4.626)).toBe('even');
  });

  it('a fiş with no metal at all says so instead of claiming a balance', () => {
    // A collection against a cari balance. "Denk" would say two amounts cancelled; none existed.
    expect(directionOf(0, 0)).toBe('cash');
  });

  it('does not turn float residue into a direction', () => {
    // 0,1 + 0,2 is 0,30000000000000004 in a double, so a swap of those halves subtracts to 5,5e-17.
    // Unfloored, the card leads with "+0,00 Has" — a gain of none where the answer is a swap.
    const swap = 0.1 + 0.2;

    expect(directionOf(swap, 0.3)).toBe('even');
  });

  it('keeps what prints as a figure and drops what prints as zero', () => {
    // Has prints at two decimals: 0,005 g reads "0,01", 0,004 g reads "0,00". The ledger still holds
    // the 0,004; the card just has nothing to say about it.
    expect(directionOf(0.005, 0)).toBe('in');
    expect(directionOf(0, 0.005)).toBe('out');
    expect(directionOf(0.004, 0)).toBe('cash');
  });

  it('keeps a five-milligram difference whichever side of 0,005 the double lands on', () => {
    // 1,505 − 1,5 is 0,004999999999999893 in a double. A floor of exactly 0,005 read it as a swap.
    expect(directionOf(1.505, 1.5)).toBe('in');
    expect(directionOf(1.5, 1.505)).toBe('out');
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

describe('counterpartyLabelOf', () => {
  const t = ((key: string) => key) as TranslateFn;

  it('names the counterparty the reader may see', () => {
    expect(counterpartyLabelOf({ counterpartyId: 7, counterpartyName: 'Ayşe Yılmaz' }, t)).toBe(
      'Ayşe Yılmaz',
    );
  });

  it('calls a fiş with nobody on it a walk-in', () => {
    expect(counterpartyLabelOf({ counterpartyId: null, counterpartyName: null }, t)).toBe(
      'sale.walkIn',
    );
  });

  it('never calls a fiş to a withheld workshop a walk-in', () => {
    // The server keeps the id and withholds the name of a counterparty outside the reader's sight.
    expect(counterpartyLabelOf({ counterpartyId: 12, counterpartyName: null }, t)).toBe(
      'sale.withheldCounterparty',
    );
  });
});
