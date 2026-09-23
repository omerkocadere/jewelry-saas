import type { DisplayCurrency, SettlementUnit, ValuableKind } from '@core/api/models';
import { describe, expect, it } from 'vitest';
import { defaultPurity, isPricedAtPar, purityOptionsFor, valuablesOf } from './valuable';

/**
 * The two rules a screen must not decide for itself: which karat a kind opens on, and when money has
 * no price. Both were duplicated across four dialogs before they lived here, and both were wrong in
 * at least one of them.
 */
describe('defaultPurity', () => {
  it.each([
    ['GoldBar', '24K'],
    ['ScrapGold', '24K'],
    ['SilverBar', '999'],
  ] as const)('opens %s on %s', (kind, expected) => {
    expect(defaultPurity(kind)).toBe(expected);
  });

  it('never opens a kind on a karat its own select cannot show', () => {
    const kinds: ValuableKind[] = ['ScrapGold', 'GoldBar', 'SilverBar'];

    for (const kind of kinds) {
      expect(purityOptionsFor(kind)).toContain(defaultPurity(kind));
    }
  });
});

describe('purityOptionsFor', () => {
  it('offers a silver bar the one hallmark the market quotes', () => {
    // Mirrors `KaratFineness.SilverBarKarats`. A 925 ingot has no market to price against, and
    // sterling that walks in is jewelry, which already has a home.
    expect(purityOptionsFor('SilverBar')).toEqual(['999']);
  });

  it('keeps hurda on gold karats alone', () => {
    // Scrap is only gold. A silver purity offered here would be a line the backend refuses.
    expect(purityOptionsFor('ScrapGold')).toEqual(['8K', '10K', '14K', '18K', '21K', '22K', '24K']);
  });
});

describe('isPricedAtPar', () => {
  const par = (currency: SettlementUnit, quotedIn: DisplayCurrency, kind: ValuableKind = 'Cash') =>
    isPricedAtPar(kind, currency, quotedIn);

  it('is par when the money is already in the currency the document is quoted in', () => {
    expect(par('TRY', 'TRY')).toBe(true);
    expect(par('USD', 'USD')).toBe(true);
  });

  it('is not par for a foreign note — that rate is real and the seller may argue it', () => {
    expect(par('USD', 'TRY')).toBe(false);
    // Sterling has no pair on the feed at all, so it must reach the unit price field to be typed.
    expect(par('GBP', 'TRY')).toBe(false);
  });

  it('is never par for metal, whatever the currency field happens to hold', () => {
    // A scrap line carries a currency only because the draft is one flat object; it means nothing
    // here, and reading it as "TRY against TRY" would hide the gram price.
    expect(par('TRY', 'TRY', 'ScrapGold')).toBe(false);
    expect(par('TRY', 'TRY', 'GoldCoin')).toBe(false);
    expect(par('PureGoldGram', 'TRY', 'Cash')).toBe(false);
  });
});

describe('valuablesOf', () => {
  const coins = [
    {
      id: 7,
      code: 'YARIM_YENI',
      gramWeight: 3.5,
      fineness: 0.916,
      pureGoldGrams: 3.2,
      displayOrder: 2,
      isActive: true,
    },
    {
      id: 3,
      code: 'CEYREK_YENI',
      gramWeight: 1.75,
      fineness: 0.916,
      pureGoldGrams: 1.6,
      displayOrder: 1,
      isActive: true,
    },
  ];

  it('offers every coin it is handed, in the catalog display order', () => {
    // The tray reads like the jeweler's own board: çeyrek before yarım, whatever order the ids are in.
    expect(valuablesOf('GoldCoin', coins).map((ref) => ref.goldCoinId)).toEqual([3, 7]);
  });

  it('offers a bar at the three hallmarks a bar exists at, and nothing else', () => {
    expect(valuablesOf('GoldBar', coins).map((ref) => ref.purity)).toEqual(['14K', '22K', '24K']);
  });

  it('offers only the money a drawer can take in', () => {
    expect(valuablesOf('Cash', coins).map((ref) => ref.currency)).toEqual(['TRY', 'USD', 'EUR']);
  });

  it('names each valuable by exactly the one detail its kind carries', () => {
    const [scrap] = valuablesOf('ScrapGold', coins);

    expect(scrap).toEqual({
      kind: 'ScrapGold',
      currency: null,
      purity: scrap.purity,
      goldCoinId: null,
    });
  });
});
