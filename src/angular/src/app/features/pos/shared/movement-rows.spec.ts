import type { SaleDocumentDto, SaleTenderDto } from '@core/api/models';
import type { ValuableNamer } from '@shared/valuables/valuable';
import { describe, expect, it } from 'vitest';
import { toMovementRows, type MovementRowContext } from './movement-rows';

/**
 * The sentence under a hurda line's earnings ladder, and the case it was written blind to.
 *
 * <p>A shop buys 24K scrap at 985 milyem and receives metal at 995: the ten-milyem gap is the
 * refinery's, held back from the fiş's earnings and sitting in the drawer as real gold. The mirror
 * case — a buying milyem set <i>above</i> the hallmark — is allowed on purpose by
 * <c>SaveValuationSettingsCommandValidator</c>, and it inverts every part of that sentence: the metal
 * is not in the drawer, and earnings, being <c>book − paid</c>, read high by the whole gap.</p>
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

function noteFor(tender: SaleTenderDto) {
  const sale = { currency: 'TRY', items: [], tenders: [tender] } as unknown as SaleDocumentDto;
  return toMovementRows(sale, 'in', context)[0].basisNote;
}

describe('milyem note', () => {
  it('names the refinery share when the shop bought under the hallmark', () => {
    // Book 68.950 ÷ 7.000 = 9,850 has against 9,950 of metal. The 0,100 is the shop's, but not yet.
    expect(noteFor(scrapTender())).toEqual({
      text: 'sale.basis.milyemNote|{"amount":"0.100"}',
      tone: 'neutral',
    });
  });

  it('warns instead of claiming the metal is in the drawer, when book value is above the metal', () => {
    // 70.000 ÷ 7.000 = 10,000 has booked against 9,950 actually weighed.
    expect(noteFor(scrapTender({ standardAmount: 70_000 }))).toEqual({
      text: 'sale.basis.milyemShort|{"amount":"0.050"}',
      tone: 'warn',
    });
  });

  it('never renders a signed figure into a sentence that already carries the direction', () => {
    // The bug this pair exists for: one key with a hard-coded "+" printed the deficit as "+-0.050".
    const short = noteFor(scrapTender({ standardAmount: 70_000 }));

    expect(short?.text).not.toContain('-');
    expect(short?.text).not.toContain('+');
  });

  it('says nothing when the shop bought at exactly the hallmark', () => {
    // 9,950 × 7.000 = 69.650. No gap, so no sentence — an explicit "0,000" would read as a figure
    // worth chasing.
    expect(noteFor(scrapTender({ standardAmount: 69_650 }))).toBeNull();
  });

  it('says nothing about a line that carries no metal', () => {
    const cash = scrapTender({
      tenderKind: 'Cash',
      asset: { kind: 'Cash', currency: 'TRY', purity: null, goldCoinId: null, assetKey: 'CASH:TRY' },
      pureGoldGrams: 0,
    } as Partial<SaleTenderDto>);

    expect(noteFor(cash)).toBeNull();
  });

  it('says nothing when the fiş was written without a has rate', () => {
    // No rate, no has, no comparison. Dividing by a missing rate is how a note becomes an Infinity.
    const sale = { currency: 'TRY', items: [], tenders: [scrapTender()] } as unknown as SaleDocumentDto;

    expect(toMovementRows(sale, 'in', { ...context, pureGoldRate: null })[0].basisNote).toBeNull();
  });
});
