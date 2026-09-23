import type { BoardPriceDto } from '@core/api/models';
import type { ValuableRef } from '@shared/valuables/valuable';
import { describe, expect, it } from 'vitest';
import { boardPrices, boardUsable } from './price-board';

const ceyrek: ValuableRef = { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 3 };
const bar22: ValuableRef = { kind: 'GoldBar', currency: null, purity: '22K', goldCoinId: null };
const lira: ValuableRef = { kind: 'Cash', currency: 'TRY', purity: null, goldCoinId: null };
const dollar: ValuableRef = { kind: 'Cash', currency: 'USD', purity: null, goldCoinId: null };

function row(ref: ValuableRef, unitPrice: number | null): BoardPriceDto {
  return { valuable: { ...ref, assetKey: 'unused' }, unitPrice, rateUsed: unitPrice };
}

describe('boardPrices', () => {
  it('answers a valuable with the price the board quoted for one unit', () => {
    const prices = boardPrices([row(ceyrek, 11_250), row(bar22, 6_400)], 'TRY');

    expect(prices.priceOf(ceyrek)).toBe(11_250);
    expect(prices.priceOf(bar22)).toBe(6_400);
  });

  it('answers null — never zero — for a valuable nothing quotes', () => {
    // A zero here is a çeyrek added to the fiş for nothing by the next tap.
    const prices = boardPrices([row(ceyrek, null)], 'TRY');

    expect(prices.priceOf(ceyrek)).toBeNull();
  });

  it('answers null for a valuable the board does not carry yet', () => {
    expect(boardPrices([], 'TRY').priceOf(bar22)).toBeNull();
  });

  it('prices money in the document currency at par, board or no board', () => {
    // A lira against a lira has no rate; waiting for a request to say "1" would make the commonest
    // line on the counter wait for the network.
    expect(boardPrices([], 'TRY').priceOf(lira)).toBe(1);
    expect(boardPrices([], 'TRY').priceOf(dollar)).toBeNull();
    expect(boardPrices([row(dollar, 41.2)], 'TRY').priceOf(dollar)).toBe(41.2);
  });
});

describe('boardUsable', () => {
  const now = 1_000_000;

  it('prices nothing before the first answer', () => {
    expect(boardUsable(null, true, now)).toBe(false);
    expect(boardUsable(null, false, now)).toBe(false);
  });

  it('keeps pricing through the steady refresh of an open tray', () => {
    // The figures must not blink out every fifteen seconds while they are re-confirmed.
    expect(boardUsable(now - 15_000, true, now)).toBe(true);
    expect(boardUsable(now - 90_000, false, now)).toBe(true);
  });

  it('stops pricing an old answer while a fresh one is on its way', () => {
    // A tray reopened hours after the counter loaded must not add three çeyrek at the morning price
    // in the second before the refresh lands.
    expect(boardUsable(now - 5 * 60_000, true, now)).toBe(false);
  });
});
