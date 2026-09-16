import type { LegDto, SaleDocumentDto } from '@core/api/models';
import type { ValuableNamer } from '@shared/valuables/valuable';
import { describe, expect, it } from 'vitest';
import { toMovementRows, type MovementRowContext } from './movement-rows';

/**
 * A fiş's two columns, read off its legs: what left (pieces and drawer valuables), what arrived (the
 * tenders), and nothing else — the residual is stated once, under both.
 */

/** Only `label` and `quantity` are ever asked of the namer here; the rest of it needs an injector. */
const namer = {
  label: () => 'Hurda Altın',
  quantity: (_asset: unknown, quantity: number) => `${quantity} gr`,
} as unknown as ValuableNamer;

const context: MovementRowContext = {
  currency: 'TRY',
  // en-US because only this locale's data is registered in the test environment.
  locale: 'en-US',
  namer,
  // The key back verbatim, so a test asserts on the key rather than on a translation.
  t: ((key: string) => key) as MovementRowContext['t'],
};

function leg(overrides: Partial<LegDto>): LegDto {
  return {
    id: 'item:1',
    kind: 'Product',
    direction: 'Out',
    asset: null,
    productId: 42,
    productCode: 'YZK-001',
    productName: 'Yüzük',
    tenderKind: null,
    movementType: null,
    quantity: 1,
    unitPrice: 12_000,
    amount: 12_000,
    amountUnit: 'TRY',
    pureGoldGrams: 1.17,
    fineValue: 1.714,
    costAmount: null,
    costCurrency: null,
    profit: null,
    standardAmount: null,
    rateUsed: null,
    card: null,
    vaultId: null,
    vaultName: null,
    isReversal: false,
    actorFullName: 'Ayşe',
    description: null,
    ...overrides,
  };
}

const scrap = leg({
  id: 'tender:1',
  kind: 'Tender',
  direction: 'In',
  asset: { kind: 'ScrapGold', currency: null, purity: '14K', goldCoinId: null, assetKey: 'SCRAP:14' },
  productId: null,
  productCode: null,
  productName: null,
  tenderKind: 'ScrapGold',
  quantity: 2.6,
  unitPrice: 3_846.15,
  amount: 10_000,
  pureGoldGrams: 1.521,
  fineValue: 1.482,
  standardAmount: 10_374,
  vaultId: 2,
  vaultName: 'Vitrin',
});

const card = leg({
  id: 'tender:2',
  kind: 'Tender',
  direction: 'In',
  asset: { kind: 'Cash', currency: 'TRY', purity: null, goldCoinId: null, assetKey: 'CASH:TRY' },
  productId: null,
  productCode: null,
  productName: null,
  tenderKind: 'CreditCard',
  quantity: 2_000,
  unitPrice: 1,
  amount: 2_000,
  pureGoldGrams: 0,
  fineValue: 0.286,
  standardAmount: 2_000,
  card: { instalments: 3, commissionRate: 2.5, bearer: 'Customer', charged: 2_051.28, net: 2_000 },
  vaultId: 9,
  vaultName: 'Garanti POS',
});

const receivable = leg({
  id: 'residual:418',
  kind: 'Receivable',
  direction: 'In',
  productId: null,
  productCode: null,
  productName: null,
  quantity: 5_000,
  unitPrice: null,
  amount: 5_000,
  pureGoldGrams: 0,
  fineValue: 0.714,
});

const sale = {
  currency: 'TRY',
  legs: [leg({}), scrap, card, receivable],
} as unknown as SaleDocumentDto;

describe('the fiş columns', () => {
  it('puts what left the shop on the out side', () => {
    const rows = toMovementRows(sale, 'out', context);

    expect(rows.map((row) => row.id)).toEqual(['item:1']);
    expect(rows[0]).toMatchObject({
      code: 'productOut',
      label: 'YZK-001 · Yüzük',
      amount: 12_000,
      unit: null,
      fineValue: 1.714,
    });
  });

  it('puts the tenders on the in side, and leaves the residual to the totals', () => {
    const rows = toMovementRows(sale, 'in', context);

    expect(rows.map((row) => row.id)).toEqual(['tender:1', 'tender:2']);
  });

  it('prints the shop standard only where the counter agreed something else', () => {
    const [hurda, slip] = toMovementRows(sale, 'in', context);

    expect(hurda.standardAmount).toBe(10_374);
    expect(slip.standardAmount).toBeNull();
  });

  it('carries a card own terms: the charge, the customer-borne rate, and where it landed', () => {
    const slip = toMovementRows(sale, 'in', context)[1];

    expect(slip.code).toBe('cardIn');
    expect(slip.chargedAmount).toBe(2_051.28);
    expect(slip.netAmount).toBeNull();
    expect(slip.customerCommissionRate).toBe(2.5);
    expect(slip.notes).toEqual(['3 sale.instalmentsShort', 'Garanti POS']);
  });

  it('never names the drawer on a hurda: only a card or a havale lands elsewhere', () => {
    expect(toMovementRows(sale, 'in', context)[0].notes).toEqual([]);
  });

  it('keeps a withheld has value absent rather than zero', () => {
    const redacted = { currency: 'TRY', legs: [leg({ fineValue: null })] } as unknown as SaleDocumentDto;

    expect(toMovementRows(redacted, 'out', context)[0].fineValue).toBeNull();
  });
});
