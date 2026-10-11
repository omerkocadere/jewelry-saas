import { describe, expect, it } from 'vitest';
import { isSameValuable, type ValuableRef, type ValuableStock } from '../valuable';
import { paletteTiles } from './palette-tiles';

const ceyrek: ValuableRef = { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 3 };
const yarim: ValuableRef = { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 7 };
const tam: ValuableRef = { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 9 };

/** A stock answered from a short list — whatever it does not name, it holds none of. */
function holding(...rows: [ValuableRef, number][]): ValuableStock {
  return {
    quantityOf: (ref) => rows.find(([held]) => isSameValuable(held, ref))?.[1] ?? 0,
  };
}

const nothing = holding();
const gold22: ValuableRef = { kind: 'Gold', currency: null, purity: '22K', goldCoinId: null };

describe('paletteTiles', () => {
  it('shows every valuable where nothing bounds what can be taken', () => {
    // Buying and depositing are never capped by what the drawer already holds, so nothing is folded
    // away and nothing is greyed.
    const { shown, hidden } = paletteTiles([ceyrek, yarim], {
      stock: null,
      added: nothing,
      replaces: nothing,
      prices: null,
    });

    expect(shown.map((tile) => tile.ref)).toEqual([ceyrek, yarim]);
    expect(hidden).toEqual([]);
    expect(shown.every((tile) => !tile.disabled && tile.onHand === null)).toBe(true);
  });

  it('folds away what the drawer holds none of, so the tray opens on what can be sold', () => {
    const { shown, hidden } = paletteTiles([ceyrek, yarim, tam], {
      stock: holding([ceyrek, 14]),
      added: nothing,
      replaces: nothing,
      prices: null,
    });

    expect(shown.map((tile) => tile.ref)).toEqual([ceyrek]);
    expect(hidden.map((tile) => tile.ref)).toEqual([yarim, tam]);
    expect(hidden.every((tile) => tile.disabled)).toBe(true);
    expect(shown[0].onHand).toBe(14);
  });

  it('keeps a used-up valuable on show once it is on the list, greyed', () => {
    // The last çeyrek went into the basket: the tile has to stay where the seller just tapped it, with
    // its count, rather than vanish into the fold.
    const { shown, hidden } = paletteTiles([ceyrek], {
      stock: holding([ceyrek, 0]),
      added: holding([ceyrek, 3]),
      replaces: holding([ceyrek, 3]),
      prices: null,
    });

    expect(hidden).toEqual([]);
    expect(shown[0]).toMatchObject({ added: 3, onHand: 0, disabled: true });
  });

  it('carries what is already on the list and the price of one unit', () => {
    const { shown } = paletteTiles([ceyrek, yarim], {
      stock: null,
      added: holding([yarim, 2]),
      replaces: holding([yarim, 2]),
      prices: { priceOf: (ref) => (isSameValuable(ref, ceyrek) ? 11_250 : null) },
    });

    expect(shown.map((tile) => [tile.added, tile.price])).toEqual([
      [0, 11_250],
      [2, null],
    ]);
  });

  it('keeps a weighed tile open while its line can still be corrected', () => {
    // The whole 20 g is on the list: nothing more can be given, but the tile is also how 20 g is
    // corrected to 15 g, and the box allows that.
    const { shown } = paletteTiles([gold22], {
      stock: holding([gold22, 0]),
      added: holding([gold22, 20]),
      replaces: holding([gold22, 20]),
      prices: null,
    });

    expect(shown[0].disabled).toBe(false);
  });

  it('closes a coin tile once the drawer has no more to give, line or no line', () => {
    const { shown } = paletteTiles([ceyrek], {
      stock: holding([ceyrek, 0]),
      added: holding([ceyrek, 2]),
      replaces: holding([ceyrek, 2]),
      prices: null,
    });

    expect(shown[0].disabled).toBe(true);
  });
});
