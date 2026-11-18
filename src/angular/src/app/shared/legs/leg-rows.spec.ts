import type { LegDto } from '@core/api/models';
import { formatMoney, formatRate } from '@shared/money';
import type { ValuableNamer } from '@shared/valuables/valuable';
import { describe, expect, it } from 'vitest';
import { fineUnitOf, fixedCostTotals, legTotals, toLegRows, type LegRowContext } from './leg-rows';

/**
 * A fiş laid out as legs: what left, what arrived, what was left on the account — and the has
 * difference between them, which is the whole of what the fiş earned.
 *
 * <p>Figures are the pinned examples of the profit model: has altın at ₺7.000, 14K has milyem 0,570.
 * Test fiş #1 sells a ring carrying 1,714 has for 2,60 gr of 14K hurda (1,482) and ₺2.000 (0,286),
 * and earns 0,054.</p>
 */

/** Only `label` and `quantity` are ever asked of the namer here; the rest of it needs an injector. */
const namer = {
  label: (asset: { kind: string; purity: string | null }) =>
    asset.kind === 'Cash' ? 'Türk Lirası' : `${asset.purity} Altın`,
  quantity: (_asset: unknown, quantity: number) => `${quantity} gr`,
} as unknown as ValuableNamer;

const DRAWER = 2;
const BANK = 9;

const context: LegRowContext = {
  vaultId: DRAWER,
  metal: 'PureGoldGram',
  // en-US because only this locale's data is registered in the test environment.
  locale: 'en-US',
  namer,
  // The key back verbatim, so a test asserts on the key rather than on a translation.
  t: ((key: string) => key) as LegRowContext['t'],
};

const lira = (value: number) => formatMoney(value, 'en-US', 'TRY');

function leg(overrides: Partial<LegDto>): LegDto {
  return {
    id: 'item:1',
    kind: 'Product',
    direction: 'Out',
    asset: null,
    productCode: 'YZK-001',
    productName: 'Yüzük',
    tenderKind: null,
    movementType: null,
    quantity: 1,
    unitPrice: 12_000,
    amount: 12_000,
    amountUnit: 'TRY',
    fineValue: 1.714,
    costAmount: null,
    costCurrency: null,
    profit: null,
    standardAmount: null,
    rateUsed: null,
    card: null,
    vaultId: null,
    vaultName: null,
    actorFullName: 'Ayşe',
    description: null,
    ...overrides,
  };
}

const tender = (overrides: Partial<LegDto>): LegDto =>
  leg({
    kind: 'Tender',
    direction: 'In',
    productCode: null,
    productName: null,
    vaultId: DRAWER,
    vaultName: 'Vitrin',
    ...overrides,
  });

const ring = leg({});

const scrap = tender({
  id: 'tender:1',
  asset: {
    kind: 'Gold',
    currency: null,
    purity: '14K',
    goldCoinId: null,
    assetKey: 'GOLD:14',
  },
  tenderKind: 'Gold',
  quantity: 2.6,
  unitPrice: 3_846.15,
  amount: 10_000,
  fineValue: 1.482,
  standardAmount: 10_374,
});

const cash = tender({
  id: 'tender:2',
  asset: { kind: 'Cash', currency: 'TRY', purity: null, goldCoinId: null, assetKey: 'CASH:TRY' },
  tenderKind: 'Cash',
  quantity: 2_000,
  unitPrice: 1,
  amount: 2_000,
  fineValue: 0.286,
  standardAmount: 2_000,
});

/** Test fiş #1, as the server sends it. */
const fis1 = [ring, scrap, cash];

describe('toLegRows', () => {
  it('reads a piece off the shelf as a sale, and says it came from the shelf', () => {
    const [row] = toLegRows([ring], context);

    expect(row).toMatchObject({
      direction: 'out',
      code: 'productOut',
      codeText: 'legs.code.productOut',
      codeName: 'legs.codeName.productOut',
      label: 'YZK-001 · Yüzük',
      amount: lira(12_000),
      // One physical piece: a quantity or a rate would only repeat the amount.
      quantity: null,
      unitPrice: null,
      place: 'legs.place.shelf',
      fine: '1.71 fineUnit.PureGoldGram',
    });
  });

  it('prints gold taken in by weight and the price per gram, and the tenant standard beside it', () => {
    const [row] = toLegRows([scrap], context);

    expect(row).toMatchObject({
      direction: 'in',
      code: 'goldIn',
      // Metal over the counter is named by what it is; its instrument would only say it again.
      label: '14K Altın',
      sublabel: null,
      quantity: '2.6 gr',
      unitPrice: `${lira(3_846.15)}/valuable.grams`,
      standardNote: `sale.standardBuy: ${lira(10_374)}`,
      // It is in the drawer the screen is about, so it names no place.
      place: null,
    });
  });

  it('names money by the instrument and the currency, and prints nothing else beside it', () => {
    const [row] = toLegRows([cash], context);

    expect(row).toMatchObject({
      code: 'cashIn',
      label: 'sale.tenderKind.Cash',
      sublabel: 'Türk Lirası',
      quantity: null,
      unitPrice: null,
      standardNote: null,
    });
  });

  it('keeps a foreign banknote count and the rate it was taken at', () => {
    const [row] = toLegRows(
      [
        tender({
          asset: {
            kind: 'Cash',
            currency: 'USD',
            purity: null,
            goldCoinId: null,
            assetKey: 'CASH:USD',
          },
          tenderKind: 'Cash',
          quantity: 100,
          unitPrice: 41,
          amount: 4_100,
        }),
      ],
      context,
    );

    // "Doları 41'den aldım" is the entire content of the line.
    expect(row.quantity).toBe('100 gr');
    expect(row.unitPrice).toBe(lira(41));
  });

  it('reads the money a leg is at par with off the leg itself, whatever the fiş was rung up in', () => {
    const euroFis = (asset: LegDto['asset'], quantity: number, unitPrice: number) =>
      tender({ asset, tenderKind: 'Cash', quantity, unitPrice, amount: 100, amountUnit: 'EUR' });
    const euro = {
      kind: 'Cash' as const,
      currency: 'EUR' as const,
      purity: null,
      goldCoinId: null,
      assetKey: 'CASH:EUR',
    };

    const [euros, lira] = toLegRows(
      [euroFis(euro, 100, 1), euroFis(cash.asset, 4_500, 0.0222)],
      context,
    );

    // A euro on a euro fiş is at par; lira on the same fiş is foreign money with a rate, in euro.
    expect(euros).toMatchObject({
      amount: formatMoney(100, 'en-US', 'EUR'),
      quantity: null,
      unitPrice: null,
    });
    // The kur keeps its four places — at money's two it printed €0.02.
    expect(lira).toMatchObject({
      quantity: '4500 gr',
      unitPrice: formatRate(0.0222, 'en-US', 'EUR'),
    });
    expect(lira.unitPrice).toBe('€0.0222');
  });

  it('draws a drawer movement by its quantity alone — it carries no money to price it', () => {
    const [row] = toLegRows(
      [
        leg({
          kind: 'VaultMovement',
          direction: 'Out',
          asset: cash.asset,
          productCode: null,
          productName: null,
          movementType: 'Expense',
          quantity: 5_000,
          unitPrice: null,
          amount: null,
          amountUnit: null,
          fineValue: null,
          vaultId: DRAWER,
        }),
      ],
      context,
    );

    expect(row).toMatchObject({
      code: 'cashOut',
      label: 'Türk Lirası',
      amount: null,
      quantity: '5000 gr',
      unitPrice: null,
      cardNotes: [],
      standardNote: null,
      fine: null,
      place: null,
    });
  });

  it('names the bank a card landed in, and prints the card terms line by line', () => {
    const [row] = toLegRows(
      [
        tender({
          asset: cash.asset,
          tenderKind: 'CreditCard',
          quantity: 2_000,
          amount: 2_000,
          card: {
            instalments: 3,
            commissionRate: 2.5,
            bearer: 'Customer',
            charged: 2_051.28,
            net: 2_000,
          },
          vaultId: BANK,
          vaultName: 'Garanti POS',
        }),
      ],
      context,
    );

    expect(row.code).toBe('cardIn');
    expect(row.place).toBe('Garanti POS');
    expect(row.cardNotes).toEqual([
      '3 sale.instalmentsShort',
      `sale.cardCharged: ${lira(2_051.28)} (sale.commissionRate %2.50)`,
    ]);
  });

  it('states the charge of a store-borne card, and never prints the tenant rate', () => {
    // The server's shape: a card leg's amount is the tender's LineAmount, which is the net.
    const [row] = toLegRows(
      [
        tender({
          asset: cash.asset,
          tenderKind: 'CreditCard',
          amount: 1_950,
          card: {
            instalments: 1,
            commissionRate: 2.5,
            bearer: 'Store',
            charged: 2_000,
            net: 1_950,
          },
          vaultId: BANK,
          vaultName: 'Garanti POS',
        }),
      ],
      context,
    );

    expect(row.cardNotes).toEqual([`sale.cardCharged: ${lira(2_000)}`]);
  });

  it('marks a leg in an account removed since the fiş as elsewhere all the same', () => {
    const [row] = toLegRows(
      [tender({ tenderKind: 'BankTransfer', asset: cash.asset, vaultId: BANK, vaultName: null })],
      context,
    );

    expect(row.code).toBe('transferIn');
    expect(row.place).toBe('legs.place.unknown');
  });

  it('reads what the customer still owes as CA, and what the tenant owes as CB, both on account', () => {
    const [owed, owing] = toLegRows(
      [
        leg({
          id: 'residual:1',
          kind: 'Receivable',
          direction: 'In',
          amount: 5_000,
          fineValue: 0.714,
        }),
        leg({ id: 'residual:2', kind: 'Payable', direction: 'Out', amount: 500, fineValue: 0.071 }),
      ],
      context,
    );

    expect(owed).toMatchObject({
      code: 'receivableIn',
      codeText: 'legs.code.receivableIn',
      label: 'legs.receivable',
      direction: 'in',
      place: 'legs.place.account',
      quantity: null,
    });
    expect(owing).toMatchObject({
      code: 'payableOut',
      label: 'legs.payable',
      direction: 'out',
      place: 'legs.place.account',
    });
  });

  it('prints a debt carried in has in has, to the milligram', () => {
    const [row] = toLegRows(
      [leg({ kind: 'Receivable', direction: 'In', amount: 0.714, amountUnit: 'PureGoldGram' })],
      context,
    );

    expect(row.amount).toBe('0.71 fineUnit.PureGoldGram');
  });

  it('reads what leaves the drawer by what it is made of — change is a cash exit, not a sale', () => {
    const coin = {
      kind: 'GoldCoin',
      currency: null,
      purity: null,
      goldCoinId: 1,
      assetKey: 'COIN:1',
    };
    const drawerItem = (asset: LegDto['asset']) =>
      leg({ kind: 'DrawerItem', asset, vaultId: DRAWER });

    const rows = toLegRows(
      [drawerItem(coin as LegDto['asset']), drawerItem(cash.asset), drawerItem(scrap.asset)],
      context,
    );

    expect(rows.map((row) => [row.code, row.place])).toEqual([
      ['coinOut', null],
      ['cashOut', null],
      ['goldOut', null],
    ]);
  });

  it('prints a silver fiş in has gümüş, never in has', () => {
    const [row] = toLegRows([leg({ fineValue: 45 })], { ...context, metal: fineUnitOf('Silver') });

    expect(row.fine).toBe('45.00 fineUnit.PureSilverGram');
  });

  it('draws no has line where the server withheld it', () => {
    const [row] = toLegRows([leg({ fineValue: null })], context);

    expect(row.fineValue).toBeNull();
    expect(row.fine).toBeNull();
  });
});

describe('legTotals', () => {
  it('adds up the two sides of test fiş #1: 1,714 out, 1,768 in — the 0,054 it stored', () => {
    expect(legTotals(toLegRows(fis1, context))).toEqual({ outgoing: 1.714, incoming: 1.768 });
  });

  it('counts a receivable as has arriving and a payable as has leaving', () => {
    // Ring 1,714 against ₺7.000 in cash (1,000) and ₺5.000 left on account (0,714).
    const rows = toLegRows(
      [
        ring,
        tender({ ...cash, amount: 7_000, fineValue: 1 }),
        leg({
          id: 'residual:1',
          kind: 'Receivable',
          direction: 'In',
          amount: 5_000,
          fineValue: 0.714,
        }),
        leg({
          id: 'residual:2',
          kind: 'Payable',
          direction: 'Out',
          amount: 500,
          fineValue: 0.071,
        }),
      ],
      context,
    );

    expect(legTotals(rows)).toEqual({ outgoing: 1.785, incoming: 1.714 });
  });

  it('removes the binary residue a sum of has figures leaves behind', () => {
    const rows = toLegRows(
      [ring, scrap, tender({ ...cash, fineValue: 0.1 }), tender({ ...cash, fineValue: 0.2 })],
      context,
    );

    expect(legTotals(rows).incoming).toBe(1.782);
  });

  it('has no total for a side with one unvalued leg', () => {
    const rows = toLegRows([ring, scrap, tender({ ...cash, fineValue: null })], context);

    expect(legTotals(rows)).toEqual({ outgoing: 1.714, incoming: null });
  });
});

describe('fixed-cost figures', () => {
  const metal = { ...context, metal: fineUnitOf('FixedCost') };

  const watch = leg({
    productCode: 'SAAT-1',
    productName: 'Saat',
    amount: 9_000,
    fineValue: null,
    costAmount: 100,
    costCurrency: 'EUR',
    profit: 100,
  });

  const strap = leg({
    id: 'item:2',
    productCode: 'KYS-1',
    productName: 'Kayış',
    amount: 800,
    fineValue: null,
    costAmount: 500,
    costCurrency: 'TRY',
    profit: 300,
  });

  it('prints a watch sold for ₺9.000 as bought €100, sold €200, earned €100', () => {
    const [row] = toLegRows([watch], metal);

    expect(row.fixedCost).toEqual({ currency: 'EUR', cost: 100, sale: 200, profit: 100 });
    // A watch has no has value.
    expect(row.fine).toBeNull();
  });

  it('adds up what the pieces cost and fetched, per currency and never across, euro first', () => {
    const change = leg({ kind: 'DrawerItem', asset: cash.asset, fineValue: null });

    expect(fixedCostTotals(toLegRows([strap, watch, watch, change], metal))).toEqual([
      { currency: 'EUR', cost: 200, sale: 400 },
      { currency: 'TRY', cost: 500, sale: 800 },
    ]);
  });

  it('draws no totals at all for a reader whose pieces carry no figures', () => {
    const withheld = leg({ fineValue: null, costAmount: null, costCurrency: null, profit: null });

    expect(fixedCostTotals(toLegRows([withheld, watch], metal))).toBeNull();
  });
});
