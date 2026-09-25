import type { DisplayCurrency, SettlementUnit, TenderKind, ValuableKind } from '@core/api/models';
import { describe, expect, it } from 'vitest';
import {
  defaultPurity,
  enteredQuantity,
  formatUnitPrice,
  isPricedAtPar,
  kindLabelKey,
  kindsWithStock,
  purityOptionsFor,
  steppedQuantity,
  stockLess,
  tallyOf,
  valuablesOf,
  type ValuableRef,
  type ValuableStock,
} from './valuable';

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

/**
 * The list rules every palette-fed list shares — the POS baskets and the drawer dialogs' lines. Each
 * had its own copy, and a copy that rounded differently was a badge that disagreed with its line.
 */
describe('palette lists', () => {
  const ceyrek: ValuableRef = { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 3 };
  const lira: ValuableRef = { kind: 'Cash', currency: 'TRY', purity: null, goldCoinId: null };
  const scrap22: ValuableRef = {
    kind: 'ScrapGold',
    currency: null,
    purity: '22K',
    goldCoinId: null,
  };

  const stockOf = (...rows: [ValuableRef, number][]): ValuableStock =>
    tallyOf(
      rows.map(([ref, quantity]) => ({ ref, quantity })),
      (row) => row.ref,
    );

  it('tallies every row of a valuable, rounded as the ledger stores it', () => {
    const rows = [
      { ref: scrap22, quantity: 0.1 },
      { ref: scrap22, quantity: 0.2 },
      { ref: ceyrek, quantity: 2 },
      { ref: null, quantity: 1 },
    ];
    const tally = tallyOf(rows, (row) => row.ref);

    expect(tally.quantityOf(scrap22)).toBe(0.3);
    expect(tally.quantityOf(ceyrek)).toBe(2);
    expect(tally.quantityOf(lira)).toBe(0);
  });

  it('adds a tap to the line, and makes a typed weight the line', () => {
    expect(enteredQuantity(2, { ref: ceyrek, quantity: 1, replace: false })).toBe(3);
    expect(enteredQuantity(3.1, { ref: scrap22, quantity: 5, replace: true })).toBe(5);
    expect(enteredQuantity(0.1, { ref: scrap22, quantity: 0.2, replace: false })).toBe(0.3);
  });

  it('steps a counted line by one, never below one', () => {
    expect(steppedQuantity(2, 1)).toBe(3);
    expect(steppedQuantity(1, -1)).toBe(1);
  });

  it('leaves what a list has not yet spoken for, rounded', () => {
    const left = stockLess(stockOf([scrap22, 7.3]), stockOf([scrap22, 0.2]));

    expect(left.quantityOf(scrap22)).toBe(7.1);
    expect(left.quantityOf(ceyrek)).toBe(0);
  });

  it('closes a kind only once nothing of it is left in any of its valuables', () => {
    const stock = stockOf([ceyrek, 2], [lira, 0]);

    expect([...kindsWithStock(stock, [ceyrek, lira, scrap22])]).toEqual(['GoldCoin']);
  });
});

describe('formatUnitPrice', () => {
  const t = (key: string) => ({ 'valuable.grams': 'gr', 'valuable.pieces': 'adet' })[key] ?? key;

  it('writes what the price is per, with no space before the slash', () => {
    expect(formatUnitPrice(3846.15, 'ScrapGold', 'TRY', 'en-US', t)).toBe('₺3,846.15/gr');
    expect(formatUnitPrice(42987.36, 'GoldCoin', 'TRY', 'en-US', t)).toBe('₺42,987.36/adet');
  });

  it('writes no denominator for money, whose rate is per unit of itself, or for a piece', () => {
    expect(formatUnitPrice(41.2, 'Cash', 'TRY', 'en-US', t)).toBe('₺41.20');
    expect(formatUnitPrice(9000, null, 'TRY', 'en-US', t)).toBe('₺9,000.00');
  });

  it('prints a kur to its four places — a lira in dollars is not $0.02', () => {
    expect(formatUnitPrice(0.0243, 'Cash', 'USD', 'en-US', t)).toBe('$0.0243');
    expect(formatUnitPrice(41.2537, 'Cash', 'TRY', 'en-US', t)).toBe('₺41.2537');
  });
});

describe('kindLabelKey', () => {
  it('names a substance the same on both baskets', () => {
    // The items basket holds a `ValuableKind` and the tenders basket a `TenderKind`; the same
    // substance has to reach the same key or one grid calls it something the other does not.
    expect(kindLabelKey('SilverBar' as ValuableKind)).toBe(kindLabelKey('SilverBar' as TenderKind));
    expect(kindLabelKey('ScrapGold' as ValuableKind)).toBe('sale.tenderKind.ScrapGold');
  });
});
