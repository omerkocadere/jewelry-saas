import type { SaleDocumentDto, SaleItemDto, SaleTenderDto } from '@core/api/models';
import type { ValuableNamer } from '@shared/valuables/valuable';
import { describe, expect, it } from 'vitest';
import { toMovementRows, type MovementRowContext } from './movement-rows';

/**
 * The earnings ladder on a hurda line: the two rungs it shows, and the one sentence it adds.
 *
 * <p>A shop buys 24K scrap at 985 milyem and receives metal at 995. The gap is not profit yet — the
 * drawer carries the metal at the standard, and the gap becomes profit when the metal actually
 * fetches money — so the ladder shows only what the subtraction is made of, and the fine content
 * stays on the row above it where it is a fact about stock rather than an input to a sum.</p>
 *
 * <p>The mirror case is a fault and stays loud: a buying milyem set <i>above</i> the hallmark is
 * allowed on purpose by <c>SaveValuationSettingsCommandValidator</c>, and it makes the green figure
 * report a gain on a trade that lost metal.</p>
 */

const RATE = 7000;

/** Only `label` and `quantity` are ever asked of the namer here; the rest of it needs an injector. */
const namer = {
  label: () => 'Hurda Altın',
  quantity: (_asset: unknown, quantity: number) => `${quantity} gr`,
} as unknown as ValuableNamer;

const context: MovementRowContext = {
  currency: 'TRY',
  pureGoldRate: RATE,
  // en-US because only this locale's data is registered in the test environment; the decimal
  // separator is not what these tests are about.
  locale: 'en-US',
  namer,
  // The key back verbatim with its params, so a test asserts on the key and the figure rather than
  // on a translation that is free to be reworded.
  t: ((key: string, params?: Record<string, unknown>) =>
    params ? `${key}|${JSON.stringify(params)}` : key) as MovementRowContext['t'],
};

/**
 * One 10 g line of 24K scrap. `standardAmount` is the shop's book value in money — what moves between
 * the cases — while `pureGoldGrams` is the metal, which does not.
 *
 * <p>`standardPureGoldGrams` is that book value in has, and the server computes it: the screen used
 * to divide the money by the rate itself, in a double, with a rounding rule that disagreed with the
 * ledger's on negatives. The two travel together here because they are the same fact twice.</p>
 */
function scrapTender(overrides: Partial<SaleTenderDto> = {}): SaleTenderDto {
  return {
    id: 1,
    tenderKind: 'ScrapGold',
    asset: {
      kind: 'ScrapGold',
      currency: null,
      purity: '24K',
      goldCoinId: null,
      assetKey: 'SCRAP:24',
    },
    quantity: 10,
    unitPrice: 6000,
    lineAmount: 60000,
    chargedAmount: 60000,
    netAmount: 60000,
    pureGoldGrams: 9.95,
    standardAmount: 68_950,
    // 68.950 ÷ 7.000
    standardPureGoldGrams: 9.85,
    pureGoldValue: 8.571,
    profitPureGoldGrams: 1.279,
    rateUsed: RATE,
    instalments: null,
    commissionRate: null,
    commissionBearer: null,
    settlementVaultId: null,
    bankAccountName: null,
    description: null,
    ...overrides,
  } as SaleTenderDto;
}

function rowFor(tender: SaleTenderDto) {
  const sale = { currency: 'TRY', items: [], tenders: [tender] } as unknown as SaleDocumentDto;
  return toMovementRows(sale, 'in', context)[0];
}

const noteFor = (tender: SaleTenderDto) => rowFor(tender).basisNote;

/** Each rung as "label|figure", so a reworded translation cannot fail the test. */
const ladderFor = (tender: SaleTenderDto) =>
  rowFor(tender).basis.map((rung) => `${rung.label}|${rung.value.split(' ')[0]}`);

describe('the earnings ladder', () => {
  it('shows the two rungs the subtraction is made of, and not the metal content', () => {
    // 68.950 ÷ 7.000 = 9,850 standing value against 8,571 paid. The metal's own 9,950 is on the row
    // above, not here: standing in the ladder it invited a subtraction the fiş does not make.
    expect(ladderFor(scrapTender())).toEqual(['sale.basis.book|9.850', 'sale.basis.paid|8.571']);
  });

  it('says nothing extra when the standard sits under the metal, which is the ordinary case', () => {
    expect(noteFor(scrapTender())).toBeNull();
  });

  it('warns when the standard sits above the metal, because the gain then reads high', () => {
    // 10,000 booked against 9,950 actually weighed.
    expect(noteFor(scrapTender({ standardAmount: 70_000, standardPureGoldGrams: 10 }))).toEqual({
      text: 'sale.basis.milyemShort|{"amount":"0.050"}',
      tone: 'warn',
    });
  });

  it('never renders a signed figure into a sentence that already carries the direction', () => {
    // The bug the warning was split out for: one key with a hard-coded "+" printed "+-0.050".
    const short = noteFor(scrapTender({ standardAmount: 70_000, standardPureGoldGrams: 10 }));

    expect(short?.text).not.toContain('-');
    expect(short?.text).not.toContain('+');
  });

  it('says nothing when the standard is exactly the metal', () => {
    // 9,950 × 7.000 = 69.650. Nothing is short, so there is nothing to warn about.
    expect(
      noteFor(scrapTender({ standardAmount: 69_650, standardPureGoldGrams: 9.95 })),
    ).toBeNull();
  });

  it('draws no ladder for money in the document own currency', () => {
    const cash = scrapTender({
      tenderKind: 'Cash',
      asset: {
        kind: 'Cash',
        currency: 'TRY',
        purity: null,
        goldCoinId: null,
        assetKey: 'CASH:TRY',
      },
      pureGoldGrams: 0,
    } as Partial<SaleTenderDto>);

    expect(ladderFor(cash)).toEqual([]);
    expect(noteFor(cash)).toBeNull();
  });

  it('draws no ladder when the fiş was written without a has rate', () => {
    // No rate, no has, no comparison. Dividing by a missing rate is how a rung becomes an Infinity.
    const sale = {
      currency: 'TRY',
      items: [],
      tenders: [scrapTender()],
    } as unknown as SaleDocumentDto;
    const row = toMovementRows(sale, 'in', { ...context, pureGoldRate: null })[0];

    expect(row.basis).toEqual([]);
    expect(row.basisNote).toBeNull();
  });
});

/**
 * One line of what the shop handed over. The cash figures are the ones a jeweler met first: ₺60.000
 * paid out of a lira drawer on a lira fiş, which is 8,571 has at this rate whichever way it is asked.
 */
function payoutItem(overrides: Partial<SaleItemDto> = {}): SaleItemDto {
  return {
    id: 1,
    productId: null,
    productCode: null,
    productName: null,
    asset: { kind: 'Cash', currency: 'TRY', purity: null, goldCoinId: null, assetKey: 'CASH:TRY' },
    quantity: 60_000,
    unitPrice: 1,
    lineTotal: 60_000,
    pureGoldGrams: 0,
    costPureGoldGrams: 8.571,
    targetPureGoldGrams: null,
    realizedPureGoldGrams: 8.571,
    profitPureGoldGrams: 0,
    description: null,
    ...overrides,
  } as SaleItemDto;
}

const givenLadderFor = (item: SaleItemDto) => {
  const sale = { currency: 'TRY', items: [item], tenders: [] } as unknown as SaleDocumentDto;

  return toMovementRows(sale, 'out', context)[0].basis.map(
    (rung) => `${rung.label}|${rung.value.split(' ')[0]}`,
  );
};

describe('the ladder on what the shop gave', () => {
  it('keeps it for par money, because the drawer paid for that money too', () => {
    // The ladder was taken away from this row on the reasoning that lira has no standard against
    // itself. True of its face value and false of its cost: 50.000 taken in when has stood at 7.153
    // is held at 6,990 and is worth 7,143 going out. That gap is what the shop made by holding money
    // instead of metal, and it is the figure the old system printed on every Nakit Çıkışı row.
    const payout = payoutItem({
      costPureGoldGrams: 6.99,
      realizedPureGoldGrams: 7.143,
      profitPureGoldGrams: 0.153,
    } as Partial<SaleItemDto>);

    expect(givenLadderFor(payout)).toEqual(['sale.basis.cost|6.990', 'sale.basis.realized|7.143']);
  });

  it('keeps it for foreign cash, which does have a standard to miss', () => {
    const dollars = payoutItem({
      asset: {
        kind: 'Cash',
        currency: 'USD',
        purity: null,
        goldCoinId: null,
        assetKey: 'CASH:USD',
      },
      costPureGoldGrams: 6,
      realizedPureGoldGrams: 5.8,
      profitPureGoldGrams: -0.2,
    } as Partial<SaleItemDto>);

    expect(givenLadderFor(dollars)).toEqual(['sale.basis.cost|6.000', 'sale.basis.realized|5.800']);
  });

  it('measures a drawer line against what the drawer paid for it', () => {
    // `LineCosting.FromVault` hands this line what the drawer holds the çeyrek at, so the first rung
    // is a cost in the ordinary sense and wears the ordinary word.
    const coin = payoutItem({
      asset: { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 3, assetKey: 'COIN:3' },
      quantity: 1,
      unitPrice: 12_000,
      lineTotal: 12_000,
      costPureGoldGrams: 1.65,
      realizedPureGoldGrams: 1.714,
      profitPureGoldGrams: 0.064,
    } as Partial<SaleItemDto>);

    expect(givenLadderFor(coin)).toEqual(['sale.basis.cost|1.650', 'sale.basis.realized|1.714']);
  });

  it('measures a barcoded piece against its own cost, and shows the label it aimed at', () => {
    const ring = payoutItem({
      productId: 42,
      productCode: 'RNG-1',
      productName: 'Alyans',
      asset: null,
      quantity: 1,
      unitPrice: 40_000,
      lineTotal: 40_000,
      costPureGoldGrams: 5.131,
      targetPureGoldGrams: 6.671,
      realizedPureGoldGrams: 5.714,
      profitPureGoldGrams: 0.583,
    } as Partial<SaleItemDto>);

    expect(givenLadderFor(ring)).toEqual([
      'sale.basis.cost|5.131',
      'sale.basis.target|6.671',
      'sale.basis.realized|5.714',
    ]);
  });
});
