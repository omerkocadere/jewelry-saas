import { tallyOf, type ValuableNamer, type ValuableRef } from '@shared/valuables/valuable';
import { describe, expect, it } from 'vitest';
import { enterLine, stepLine, type ValuableLine } from './valuable-lines';

const ceyrek: ValuableRef = { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 3 };
const yarim: ValuableRef = { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 7 };
const gold22: ValuableRef = { kind: 'Gold', currency: null, purity: '22K', goldCoinId: null };

const namer = {
  label: (ref: ValuableRef) => `${ref.kind}:${ref.goldCoinId ?? ref.purity}`,
  quantity: (_: ValuableRef, quantity: number) => `${quantity}`,
} as unknown as ValuableNamer;

const tap = (ref: ValuableRef) => ({ ref, quantity: 1, replace: false });
const typed = (ref: ValuableRef, quantity: number) => ({ ref, quantity, replace: true });

/** "3 çeyrek, 10 yarım, 5 gr 22 ayar" — one drawer entry, built a tap and a weight at a time. */
describe('vault entry lines', () => {
  it('opens a line for a valuable the list does not have yet, named for the list', () => {
    const lines = enterLine([], tap(ceyrek), namer);

    expect(lines).toEqual([{ ref: ceyrek, quantity: 1, label: 'GoldCoin:3', quantityLabel: '1' }]);
  });

  it('grows a coin line on every tap, in the place it already holds', () => {
    let lines: ValuableLine[] = [];
    lines = enterLine(lines, tap(ceyrek), namer);
    lines = enterLine(lines, tap(yarim), namer);
    lines = enterLine(lines, tap(ceyrek), namer);

    expect(lines.map((line) => [line.label, line.quantity])).toEqual([
      ['GoldCoin:3', 2],
      ['GoldCoin:7', 1],
    ]);
    expect(lines[0].quantityLabel).toBe('2');
  });

  it('makes a weighed line exactly what was typed', () => {
    let lines = enterLine([], typed(gold22, 3), namer);
    lines = enterLine(lines, typed(gold22, 5), namer);

    expect(lines.map((line) => line.quantity)).toEqual([5]);
  });

  it('steps a line by one, and never below one', () => {
    let lines = enterLine([], tap(ceyrek), namer);
    lines = stepLine(lines, 0, 1, namer);
    expect(lines[0].quantity).toBe(2);

    lines = stepLine(stepLine(lines, 0, -1, namer), 0, -1, namer);
    expect(lines[0].quantity).toBe(1);
    expect(lines[0].quantityLabel).toBe('1');
  });

  it('tallies what the list holds of each valuable', () => {
    const lines = enterLine(enterLine([], tap(ceyrek), namer), tap(ceyrek), namer);
    const tally = tallyOf(lines, (line) => line.ref);

    expect(tally.quantityOf(ceyrek)).toBe(2);
    expect(tally.quantityOf(gold22)).toBe(0);
  });
});
