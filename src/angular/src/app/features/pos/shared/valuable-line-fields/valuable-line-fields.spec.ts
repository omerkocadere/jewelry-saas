import { describe, expect, it } from 'vitest';
import { standardAgainst, type StandardAgainstInput } from './valuable-line-fields';

/** A 2,60 gr hurda line the shop values at 3.990 ₺ the gram — 10.374 ₺ for the lot. */
const HURDA: StandardAgainstInput = {
  unitPrice: 3990,
  quantity: 2.6,
  agreed: 10374,
  isLot: false,
  buying: true,
};

const against = (over: Partial<StandardAgainstInput>) => standardAgainst({ ...HURDA, ...over });

describe('standardAgainst — is there anything to say, and anything to tap', () => {
  it('says nothing while the box already holds the shop own figure', () => {
    expect(against({})).toBeNull();
  });

  it('says nothing when the line has no quantity to price', () => {
    expect(against({ quantity: null, agreed: null })).toBeNull();
    expect(against({ quantity: 0, agreed: null })).toBeNull();
  });

  it('says nothing when nothing quotes the valuable', () => {
    expect(against({ unitPrice: null, agreed: null })).toBeNull();
  });

  it('offers the way back over an empty box, with no gain to state', () => {
    // The corner this exists for: clearing the price marks the field dirty, a dirty field is never
    // refilled from the feed, and without an offer here the shop's own number is unreachable.
    expect(against({ agreed: null })).toEqual({ standard: 10374, gain: null, offer: 3990 });
  });
});

describe('standardAgainst — the gain is read from the seller side of the counter', () => {
  it('counts metal taken in under its worth as a gain', () => {
    expect(against({ agreed: 10000 })?.gain).toBe(374);
  });

  it('counts metal let go under its worth as a loss', () => {
    expect(against({ agreed: 10000, buying: false })?.gain).toBe(-374);
  });

  it('counts metal let go over its worth as a gain', () => {
    expect(against({ agreed: 10800, buying: false })?.gain).toBe(426);
  });
});

describe('standardAgainst — the offer is the box own figure, so a tap makes the number come true', () => {
  it('offers one unit price while the box means one unit', () => {
    const line = against({ agreed: 10000 });

    expect(line?.standard).toBe(10374);
    expect(line?.offer).toBe(3990);
  });

  it('offers the lot money while the box means the whole line', () => {
    // Under `Lot` the printed figure and the figure a tap writes are the same number, which is the
    // whole point: the box is the line's money there, not one gram's.
    const line = against({ agreed: 10000, isLot: true });

    expect(line?.standard).toBe(10374);
    expect(line?.offer).toBe(10374);
  });

  it('offers a rate times a quantity, never a lot price divided back', () => {
    // A milyem is a price per gram. Three grams at 3.990 is 11.970 whatever basis the counter
    // settled on, and reading the standard off the agreed lot price would make it the counter own
    // number said back at them.
    expect(against({ quantity: 3, agreed: 9000, isLot: true })?.standard).toBe(11970);
  });
});
