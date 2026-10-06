import type { Karat } from '@core/api/models';
import { describe, expect, it } from 'vitest';
import type { LabourUnit } from '../labour';
import { previewPurchase, type PreviewLine } from './purchase-preview';

const line = (
  purity: Karat | null,
  grams: number | null,
  labourRate: number | null,
  labourUnit: LabourUnit,
): PreviewLine => ({ purity, grams, labourRate, labourUnit });

describe('previewPurchase', () => {
  it('owes labour quoted in milyem as has, on top of the metal', () => {
    // "Atölyeden 1.200 gram 14 ayar aldım, 40 milyem işçilik": 585 + 40 is 750 g of has, one debt.
    expect(previewPurchase([line('14K', 1200, 0.04, 'PureGoldGram')])).toEqual({
      grams: 1200,
      fineGrams: 702,
      debts: [{ unit: 'PureGoldGram', amount: 750 }],
    });
  });

  it('owes labour quoted in money in that money, beside the metal', () => {
    // The same goods at 3 dollars a gram: two debts, neither converted into the other.
    expect(previewPurchase([line('14K', 1200, 3, 'USD')])).toEqual({
      grams: 1200,
      fineGrams: 702,
      debts: [
        { unit: 'PureGoldGram', amount: 702 },
        { unit: 'USD', amount: 3600 },
      ],
    });
  });

  it('folds five lines into one has figure and one per money', () => {
    // Every half below is a real one, and each goes away from zero as the server's decimal does:
    //   14K 125,35 g @ 40 milyem → 73,32975 → 73,330 has · labour 5,014 has
    //   22K  80,10 g @ 25 milyem → 73,3716  → 73,372 has · labour 2,0025 → 2,003 has
    //   14K   0,50 g @ 3,25 USD  →  0,2925  →  0,293 has · labour 1,625 → 1,63 USD
    //   18K  42,00 g @ 150 TRY   → 31,500 has            · labour 6.300,00 TRY
    //    8K  10,10 g @ 2,4975 USD →  3,3633 →  3,363 has · labour 25,22475 → 25,22 USD
    // Has: 181,858 of metal + 7,017 of labour = 188,875 → 188,88 at the ledger's two decimals.
    const preview = previewPurchase([
      line('14K', 125.35, 0.04, 'PureGoldGram'),
      line('22K', 80.1, 0.025, 'PureGoldGram'),
      line('14K', 0.5, 3.25, 'USD'),
      line('18K', 42, 150, 'TRY'),
      line('8K', 10.1, 2.4975, 'USD'),
    ]);

    expect(preview).toEqual({
      grams: 258.05,
      fineGrams: 181.858,
      debts: [
        { unit: 'PureGoldGram', amount: 188.88 },
        { unit: 'TRY', amount: 6300 },
        { unit: 'USD', amount: 26.85 },
      ],
    });
  });

  it('agrees with the server on its own five-workshop case', () => {
    // `StockPurchaseDebtTests.ManyLines_FoldToOneHasFigure_AndOnePerCurrency`, figure for figure.
    const { debts } = previewPurchase([
      line('14K', 1000, 0.04, 'PureGoldGram'),
      line('14K', 500, 0.01, 'PureGoldGram'),
      line('18K', 200, 3, 'USD'),
      line('22K', 100, 5, 'USD'),
      line('22K', 50, 120, 'TRY'),
    ]);

    expect(debts).toEqual([
      { unit: 'PureGoldGram', amount: 1209.9 },
      { unit: 'TRY', amount: 6000 },
      { unit: 'USD', amount: 1100 },
    ]);
  });

  it('keeps the milligram on the line and debits to the centigram', () => {
    // The 18 ayar row of a wholesaler's stock book: 16.005,57 g is 12.004,178 g of has.
    expect(previewPurchase([line('18K', 16005.57, 0, 'USD')])).toEqual({
      grams: 16005.57,
      fineGrams: 12004.178,
      debts: [{ unit: 'PureGoldGram', amount: 12004.18 }],
    });
  });

  it('rounds a half the way a decimal does, where a double would lose it', () => {
    // 7,5 × 0,585 is 4,3875 exactly — and 4,387499999999999 as a double, which rounds down.
    expect(previewPurchase([line('14K', 7.5, null, 'PureGoldGram')]).fineGrams).toBe(4.388);
  });

  it('owes the metal alone for goods bought without labour', () => {
    // Not a labour debt of zero, which a ledger entry cannot be.
    expect(previewPurchase([line('22K', 100, 0, 'USD')]).debts).toEqual([
      { unit: 'PureGoldGram', amount: 91.6 },
    ]);
  });

  it('leaves out a line that is still being typed', () => {
    const preview = previewPurchase([
      line('14K', 100, 0.04, 'PureGoldGram'),
      line(null, 50, 0.04, 'PureGoldGram'),
      line('22K', null, 3, 'USD'),
      line('22K', 0, 3, 'USD'),
    ]);

    expect(preview).toEqual({
      grams: 100,
      fineGrams: 58.5,
      debts: [{ unit: 'PureGoldGram', amount: 62.5 }],
    });
  });

  it('comes to nothing before anything is typed', () => {
    expect(previewPurchase([line(null, null, null, 'PureGoldGram')])).toEqual({
      grams: 0,
      fineGrams: 0,
      debts: [],
    });
  });
});
