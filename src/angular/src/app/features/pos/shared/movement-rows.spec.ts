import type { SaleDocumentDto, SaleTenderDto } from '@core/api/models';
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
 */
function scrapTender(overrides: Partial<SaleTenderDto> = {}): SaleTenderDto {
  return {
    id: 1,
    tenderKind: 'ScrapGold',
    asset: { kind: 'ScrapGold', currency: null, purity: '24K', goldCoinId: null, assetKey: 'SCRAP:24' },
    quantity: 10,
    unitPrice: 6000,
    lineAmount: 60000,
    chargedAmount: 60000,
    netAmount: 60000,
    pureGoldGrams: 9.95,
    standardAmount: 68_950,
    pureGoldValue: 8.571,
    profitPureGoldGrams: 1.279,
    rateUsed: RATE,
    instalments: null,
    commissionRate: null,
    commissionBearer: null,
    bankAccountId: null,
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
    expect(ladderFor(scrapTender())).toEqual([
      'sale.basis.book|9.850',
      'sale.basis.paid|8.571',
    ]);
  });

  it('says nothing extra when the standard sits under the metal, which is the ordinary case', () => {
    expect(noteFor(scrapTender())).toBeNull();
  });

  it('warns when the standard sits above the metal, because the gain then reads high', () => {
    // 70.000 ÷ 7.000 = 10,000 booked against 9,950 actually weighed.
    expect(noteFor(scrapTender({ standardAmount: 70_000 }))).toEqual({
      text: 'sale.basis.milyemShort|{"amount":"0.050"}',
      tone: 'warn',
    });
  });

  it('never renders a signed figure into a sentence that already carries the direction', () => {
    // The bug the warning was split out for: one key with a hard-coded "+" printed "+-0.050".
    const short = noteFor(scrapTender({ standardAmount: 70_000 }));

    expect(short?.text).not.toContain('-');
    expect(short?.text).not.toContain('+');
  });

  it('says nothing when the standard is exactly the metal', () => {
    // 9,950 × 7.000 = 69.650. Nothing is short, so there is nothing to warn about.
    expect(noteFor(scrapTender({ standardAmount: 69_650 }))).toBeNull();
  });

  it('draws no ladder for money in the document own currency', () => {
    const cash = scrapTender({
      tenderKind: 'Cash',
      asset: { kind: 'Cash', currency: 'TRY', purity: null, goldCoinId: null, assetKey: 'CASH:TRY' },
      pureGoldGrams: 0,
    } as Partial<SaleTenderDto>);

    expect(ladderFor(cash)).toEqual([]);
    expect(noteFor(cash)).toBeNull();
  });

  it('draws no ladder when the fiş was written without a has rate', () => {
    // No rate, no has, no comparison. Dividing by a missing rate is how a rung becomes an Infinity.
    const sale = { currency: 'TRY', items: [], tenders: [scrapTender()] } as unknown as SaleDocumentDto;
    const row = toMovementRows(sale, 'in', { ...context, pureGoldRate: null })[0];

    expect(row.basis).toEqual([]);
    expect(row.basisNote).toBeNull();
  });
});
