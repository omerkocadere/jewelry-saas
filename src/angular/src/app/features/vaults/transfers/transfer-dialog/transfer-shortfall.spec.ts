import { tallyOf, valuableRefOf, type ValuableRef } from '@shared/valuables/valuable';
import { describe, expect, it } from 'vitest';
import { transferShortfall } from './transfer-shortfall';

const LIRA = valuableRefOf('Cash', { currency: 'TRY' });
const CEYREK = valuableRefOf('GoldCoin', { goldCoinId: 7 });
const SILVER = valuableRefOf('SilverBar', { purity: '999' });

interface Line {
  ref: ValuableRef;
  quantity: number;
}

/** A drawer holding exactly these lines. */
const drawer = (...lines: Line[]) => tallyOf(lines, (line) => line.ref);

describe('transferShortfall', () => {
  it('names a valuable the source drawer holds none of', () => {
    // The drawer has no silver at all; 999 silver is on the list because the list was filled before
    // this drawer was chosen, or against another one.
    const short = transferShortfall(drawer({ ref: LIRA, quantity: 1_000 }), [
      { ref: SILVER, quantity: 50 },
    ]);

    expect(short).toEqual({ ref: SILVER, missing: 50 });
  });

  it('says by how much a drawer that holds some of it falls short', () => {
    const short = transferShortfall(drawer({ ref: CEYREK, quantity: 3 }), [
      { ref: CEYREK, quantity: 5 },
    ]);

    expect(short).toEqual({ ref: CEYREK, missing: 2 });
  });

  it('lets through a list the drawer covers exactly', () => {
    const short = transferShortfall(
      drawer({ ref: CEYREK, quantity: 3 }, { ref: LIRA, quantity: 500 }),
      [
        { ref: CEYREK, quantity: 3 },
        { ref: LIRA, quantity: 500 },
      ],
    );

    expect(short).toBeNull();
  });

  it('names the first valuable that is short, not the first on the list', () => {
    const short = transferShortfall(drawer({ ref: CEYREK, quantity: 3 }), [
      { ref: CEYREK, quantity: 2 },
      { ref: SILVER, quantity: 10 },
    ]);

    expect(short).toEqual({ ref: SILVER, missing: 10 });
  });

  it('counts a valuable once however many lines carry it', () => {
    // Two lines of the same coin draw on one balance: 2 + 2 is four çeyrek out of three.
    const short = transferShortfall(drawer({ ref: CEYREK, quantity: 3 }), [
      { ref: CEYREK, quantity: 2 },
      { ref: CEYREK, quantity: 2 },
    ]);

    expect(short).toEqual({ ref: CEYREK, missing: 1 });
  });

  it('has nothing to say about an empty list', () => {
    expect(transferShortfall(drawer(), [])).toBeNull();
  });
});
