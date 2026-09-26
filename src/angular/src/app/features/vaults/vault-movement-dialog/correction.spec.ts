import type { VaultMovementType } from '@core/api/models';
import { tallyOf, valuableRefOf, type ValuableRef } from '@shared/valuables/valuable';
import { describe, expect, it } from 'vitest';
import type { HandTypedEntry } from '../vault-movements/transaction-rows';
import { correctionShortfall, TAKES_OUT, withoutEntry } from './correction';

const LIRA = valuableRefOf('Cash', { currency: 'TRY' });
const CEYREK = valuableRefOf('GoldCoin', { goldCoinId: 7 });

interface Line {
  ref: ValuableRef;
  quantity: number;
}

/** A drawer holding exactly these lines. */
const drawer = (...lines: Line[]) => tallyOf(lines, (line) => line.ref);

const entry = (movementType: VaultMovementType, ...lines: Line[]): HandTypedEntry => ({
  transactionId: 110,
  number: 'M110',
  movementType,
  lines,
  occurredAt: '2026-09-26T09:00:00Z',
  description: null,
});

/** Where the dialog puts a correction: the drawer after the wrong entry is taken back. */
const shortfall = (
  held: ReturnType<typeof drawer>,
  wrong: HandTypedEntry,
  type: VaultMovementType,
  ...sent: Line[]
) => correctionShortfall(withoutEntry(held, wrong), wrong, sent, TAKES_OUT.has(type));

describe('withoutEntry', () => {
  it('takes back what a deposit put in, and gives back what a withdrawal took', () => {
    const held = drawer({ ref: LIRA, quantity: 1_000 });

    expect(
      withoutEntry(held, entry('Deposit', { ref: LIRA, quantity: 400 })).quantityOf(LIRA),
    ).toBe(600);
    expect(
      withoutEntry(held, entry('Withdrawal', { ref: LIRA, quantity: 400 })).quantityOf(LIRA),
    ).toBe(1_400);
  });

  it('leaves the drawer as it is for an ordinary entry', () => {
    expect(withoutEntry(drawer({ ref: LIRA, quantity: 1_000 }), null).quantityOf(LIRA)).toBe(1_000);
  });
});

describe('correctionShortfall', () => {
  it('names what a deposit corrected to a smaller deposit leaves the drawer short of', () => {
    // ₺5.000 in, ₺4.800 spent since: ₺200 left. Taking the ₺5.000 back and putting ₺500 in nets to
    // −₺4.300 — what the server refuses, said before "kaydet" instead.
    const short = shortfall(
      drawer({ ref: LIRA, quantity: 200 }),
      entry('Deposit', { ref: LIRA, quantity: 5_000 }),
      'Deposit',
      { ref: LIRA, quantity: 500 },
    );

    expect(short).toEqual({ ref: LIRA, missing: 4_300 });
  });

  it('lets a correction through that the drawer covers exactly', () => {
    const short = shortfall(
      drawer({ ref: LIRA, quantity: 200 }),
      entry('Deposit', { ref: LIRA, quantity: 5_000 }),
      'Deposit',
      { ref: LIRA, quantity: 4_800 },
    );

    expect(short).toBeNull();
  });

  it('leaves a valuable the new entry takes out to the cap where it is typed', () => {
    // ₺500 withdrawn where ₺4.600 was meant, from a drawer now at ₺4.100: the palette's cap is ₺4.600,
    // and it already says so — naming it twice would be two messages for one limit.
    const short = shortfall(
      drawer({ ref: LIRA, quantity: 4_100 }),
      entry('Withdrawal', { ref: LIRA, quantity: 500 }),
      'Withdrawal',
      { ref: LIRA, quantity: 4_600 },
    );

    expect(short).toBeNull();
  });

  it('still checks a valuable of the wrong entry the new departure does not touch', () => {
    // An opening of ₺5.000 and two çeyrek, the lira since spent to ₺200, corrected to a withdrawal of
    // one çeyrek: the undo still takes the ₺5.000 out, and no cap anywhere is looking at the lira.
    const held = drawer({ ref: LIRA, quantity: 200 }, { ref: CEYREK, quantity: 2 });
    const wrong = entry(
      'OpeningBalance',
      { ref: LIRA, quantity: 5_000 },
      { ref: CEYREK, quantity: 2 },
    );

    expect(shortfall(held, wrong, 'Withdrawal', { ref: CEYREK, quantity: 1 })).toEqual({
      ref: LIRA,
      missing: 4_800,
    });
  });
});
