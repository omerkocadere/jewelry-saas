import type { BoardPriceDto, GetPriceBoardParams } from '@core/api/models';
import type { ValuableRef } from '@shared/valuables/valuable';
import { describe, expect, it } from 'vitest';
import { boardPrices, boardQuestion } from './price-board';

const ceyrek: ValuableRef = { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 3 };
const gold22: ValuableRef = { kind: 'Gold', currency: null, purity: '22K', goldCoinId: null };
const lira: ValuableRef = { kind: 'Cash', currency: 'TRY', purity: null, goldCoinId: null };
const dollar: ValuableRef = { kind: 'Cash', currency: 'USD', purity: null, goldCoinId: null };

function row(ref: ValuableRef, unitPrice: number | null): BoardPriceDto {
  return { valuable: { ...ref, assetKey: 'unused' }, unitPrice };
}

describe('boardPrices', () => {
  it('answers a valuable with the price the board quoted for one unit', () => {
    const prices = boardPrices([row(ceyrek, 11_250), row(gold22, 6_400)], 'TRY');

    expect(prices.priceOf(ceyrek)).toBe(11_250);
    expect(prices.priceOf(gold22)).toBe(6_400);
  });

  it('answers null — never zero — for a valuable nothing quotes', () => {
    // A zero here is a çeyrek added to the fiş for nothing by the next tap.
    const prices = boardPrices([row(ceyrek, null)], 'TRY');

    expect(prices.priceOf(ceyrek)).toBeNull();
  });

  it('answers null for a valuable the board does not carry yet', () => {
    expect(boardPrices([], 'TRY').priceOf(gold22)).toBeNull();
  });

  it('prices money in the document currency at par, board or no board', () => {
    // A lira against a lira has no rate; waiting for a request to say "1" would make the commonest
    // line on the counter wait for the network.
    expect(boardPrices([], 'TRY').priceOf(lira)).toBe(1);
    expect(boardPrices([], 'TRY').priceOf(dollar)).toBeNull();
    expect(boardPrices([row(dollar, 41.2)], 'TRY').priceOf(dollar)).toBe(41.2);
  });
});

/**
 * What a board is asked, and when. A request leaves for a side of the board when a tray is open to
 * show its answer and the basket has a lock to ask it on — and not again for as long as that lock is
 * the basket's, because on a lock the answer cannot change.
 */
describe('boardQuestion', () => {
  const wanted = (over: { rateLockId?: string | null; trayOpen?: boolean } = {}) => ({
    side: 'Sell' as const,
    quoteIn: 'TRY' as const,
    rateLockId: 'lock-1' as string | null,
    trayOpen: true,
    ...over,
  });

  const asked: GetPriceBoardParams = { Side: 'Sell', QuoteIn: 'TRY', RateLockId: 'lock-1' };

  /** The board as it was left: `asked` answered under an open tray, unless a test says otherwise. */
  const last = (over: { trayOpen?: boolean; failed?: boolean } = {}) => ({
    question: asked,
    trayOpen: true,
    failed: false,
    ...over,
  });

  it('asks this side on the basket’s lock as a tray opens', () => {
    expect(boardQuestion(wanted(), undefined)).toEqual(asked);
  });

  it('asks nothing while no tray is open to show the answer', () => {
    expect(boardQuestion(wanted({ trayOpen: false }), undefined)).toBeUndefined();
  });

  it('asks nothing while the basket has no live lock, and keeps no answer from the one before', () => {
    expect(boardQuestion(wanted({ rateLockId: null }), undefined)).toBeUndefined();
    expect(boardQuestion(wanted({ rateLockId: null }), last())).toBeUndefined();
  });

  it('is the very question it asked for as long as the lock is the basket’s, tray shut or open again', () => {
    // The same object, which is what keeps the request from going out a second time.
    expect(boardQuestion(wanted({ trayOpen: false }), last())).toBe(asked);
    expect(boardQuestion(wanted(), last({ trayOpen: false }))).toBe(asked);
  });

  it('asks anew under an open tray once the basket is on another lock', () => {
    expect(boardQuestion(wanted({ rateLockId: 'lock-2' }), last())).toEqual({
      Side: 'Sell',
      QuoteIn: 'TRY',
      RateLockId: 'lock-2',
    });
  });

  it('drops the question of a lock the basket left while the tray was shut', () => {
    // Kept, it would price the next tap at a figure from a snapshot the fiş is not sealed on.
    expect(
      boardQuestion(wanted({ rateLockId: 'lock-2', trayOpen: false }), last({ trayOpen: false })),
    ).toBeUndefined();
  });

  it('asks the same question a second time as a tray opens again over an ask that failed', () => {
    // Another object with the same words in it: that is what sends the request again.
    const again = boardQuestion(wanted(), last({ trayOpen: false, failed: true }));

    expect(again).toEqual(asked);
    expect(again).not.toBe(asked);
  });

  it('does not ask a failed question again while the tray it failed under stays open, or while it is shut', () => {
    // Under the open tray the failure is the tray's to show, with its retry. Nothing here retries
    // it by itself, and nothing is asked for a tray nobody is looking at.
    expect(boardQuestion(wanted(), last({ failed: true }))).toBe(asked);
    expect(boardQuestion(wanted({ trayOpen: false }), last({ failed: true }))).toBe(asked);
    expect(
      boardQuestion(wanted({ trayOpen: false }), last({ trayOpen: false, failed: true })),
    ).toBe(asked);
  });

  it('asks anew when the side or the fiş’s currency is another', () => {
    expect(boardQuestion({ ...wanted(), side: 'Buy' }, last())).not.toBe(asked);
    expect(boardQuestion({ ...wanted(), quoteIn: 'USD' }, last())).not.toBe(asked);
  });
});
