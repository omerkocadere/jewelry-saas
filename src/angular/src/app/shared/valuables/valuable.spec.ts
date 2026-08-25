import type { DisplayCurrency, SettlementUnit, ValuableKind } from '@core/api/models';
import { describe, expect, it } from 'vitest';
import { defaultPurity, isPricedAtPar, purityOptionsFor } from './valuable';

/**
 * The two rules a screen must not decide for itself: which karat a kind opens on, and when money has
 * no price. Both were duplicated across four dialogs before they lived here, and both were wrong in
 * at least one of them.
 */
describe('defaultPurity', () => {
  it.each([
    ['GoldBar', '24K'],
    ['ScrapGold', '24K'],
    ['ScrapSilver', '925'],
    ['SilverBar', '999'],
  ] as const)('opens %s on %s', (kind, expected) => {
    expect(defaultPurity(kind)).toBe(expected);
  });

  it('never opens a kind on a karat its own select cannot show', () => {
    const kinds: ValuableKind[] = ['ScrapGold', 'GoldBar', 'ScrapSilver', 'SilverBar'];

    for (const kind of kinds) {
      expect(purityOptionsFor(kind)).toContain(defaultPurity(kind));
    }
  });
});

describe('purityOptionsFor', () => {
  it('offers a silver bar the one hallmark the market quotes', () => {
    // Mirrors `KaratFineness.SilverBarKarats`. A 925 ingot has no market to price against, and
    // sterling that walks in is either jewelry or hurda — both already have a home.
    expect(purityOptionsFor('SilverBar')).toEqual(['999']);
  });

  it('keeps hurda gümüş on the full silver range', () => {
    expect(purityOptionsFor('ScrapSilver')).toEqual(['800', '835', '925', '999']);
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
