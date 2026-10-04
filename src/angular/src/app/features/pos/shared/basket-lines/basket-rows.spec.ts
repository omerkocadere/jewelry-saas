import type { TranslateFn } from '@core/i18n';
import { isSameValuable, type ValuableNamer, type ValuableRef } from '@shared/valuables/valuable';
import { describe, expect, it } from 'vitest';
import type { DraftItem, DraftTender } from '../sale-draft';
import type { BasketRow } from './basket-lines';
import {
  changedRows,
  lastEntered,
  toItemRows,
  toTenderRows,
  type BasketRowContext,
} from './basket-rows';

const ceyrek: ValuableRef = { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 3 };

const context = (onHand = 0): BasketRowContext => ({
  currency: 'TRY',
  locale: 'tr-TR',
  namer: { quantity: (_: ValuableRef, q: number) => `${q}` } as unknown as ValuableNamer,
  t: ((key: string) => key) as TranslateFn,
  stock: { quantityOf: (ref) => (isSameValuable(ref, ceyrek) ? onHand : 0) },
});

const item = (over: Partial<DraftItem>): DraftItem => ({
  productId: null,
  kind: 'GoldCoin',
  currency: null,
  purity: null,
  goldCoinId: 3,
  quantity: 2,
  basis: 'PerUnit',
  price: 11_000,
  labelPrice: null,
  productKind: null,
  description: null,
  label: 'Yeni Çeyrek',
  ...over,
});

const tender = (over: Partial<DraftTender>): DraftTender => ({
  tenderKind: 'GoldCoin',
  currency: null,
  purity: null,
  goldCoinId: 3,
  quantity: 2,
  basis: 'PerUnit',
  price: 10_900,
  card: null,
  settlementVaultId: null,
  bankAccountLabel: null,
  labelPrice: null,
  description: null,
  label: 'Yeni Çeyrek',
  ...over,
});

describe('basket row steppers', () => {
  it('lets a coin row grow only while the drawer has one more to give', () => {
    const [withStock] = toItemRows([item({})], context(1));
    const [drained] = toItemRows([item({})], context(0));

    expect(withStock.step).toEqual({ canIncrease: true, canDecrease: true });
    expect(drained.step).toEqual({ canIncrease: false, canDecrease: true });
  });

  it('never lets a coin row step below one — removing it is the cross', () => {
    const [single] = toItemRows([item({ quantity: 1 })], context(5));

    expect(single.step?.canDecrease).toBe(false);
  });

  it('offers no stepper on a weight, a lot or a scanned piece', () => {
    // A gram is typed, not counted; a lot's price is the whole line; a piece is one piece.
    const rows = toItemRows(
      [
        item({ kind: 'GoldBar', goldCoinId: null, purity: '22K' }),
        item({ basis: 'Lot', price: 30_000 }),
        item({ productId: 9, kind: null, goldCoinId: null, productKind: 'Gold' }),
      ],
      context(5),
    );

    expect(rows.map((row) => row.step)).toEqual([null, null, null]);
  });

  it('lets what the customer hands over grow without a cap', () => {
    // What the drawer receives is never bounded by what it already holds.
    const [row] = toTenderRows([tender({})], context(0));

    expect(row.step).toEqual({ canIncrease: true, canDecrease: true });
  });
});

describe('changedRows', () => {
  const row = (index: number, over: Partial<BasketRow> = {}): BasketRow => ({
    index,
    label: `Satır ${index}`,
    sublabel: null,
    quantity: '1 adet',
    rate: null,
    total: '₺100,00',
    cardNote: null,
    instalments: null,
    step: null,
    ...over,
  });

  it('lights nothing on the first paint — a restored basket was not just entered', () => {
    expect(changedRows(null, [row(0), row(1)])).toEqual([]);
  });

  it('lights the row a tap appended', () => {
    expect(changedRows([row(0)], [row(0), row(1)])).toEqual([1]);
  });

  it('lights the row a tap grew, and only that one', () => {
    const before = [row(0), row(1)];
    const after = [row(0), row(1, { quantity: '2 adet', total: '₺200,00' })];

    expect(changedRows(before, after)).toEqual([1]);
  });

  it('lights nothing when a row is removed, though the rows after it moved up', () => {
    const before = [row(0), row(1, { label: 'B' }), row(2, { label: 'C' })];
    const after = [row(0), row(1, { label: 'C' })];

    expect(changedRows(before, after)).toEqual([]);
  });

  it('lights nothing when only the drawer moved under a row', () => {
    // The last çeyrek promised elsewhere greys this row's "+" — the row itself did not change.
    const before = [row(0, { step: { canIncrease: true, canDecrease: true } })];
    const after = [row(0, { step: { canIncrease: false, canDecrease: true } })];

    expect(changedRows(before, after)).toEqual([]);
  });
});

describe('lastEntered', () => {
  const row = (index: number, over: Partial<BasketRow> = {}): BasketRow => ({
    index,
    label: `Satır ${index}`,
    sublabel: null,
    quantity: '1 adet',
    rate: null,
    total: '₺100,00',
    cardNote: null,
    instalments: null,
    step: null,
    ...over,
  });
  const baskets = (items: BasketRow[], tenders: BasketRow[]) => ({ items, tenders });

  it('names nothing on the first paint', () => {
    expect(lastEntered(null, baskets([row(0)], []), null)).toBeNull();
  });

  it('names the row a tap landed on, in whichever basket', () => {
    const before = baskets([row(0)], []);
    const after = baskets([row(0)], [row(0, { label: 'Eski Tam' })]);

    expect(lastEntered(before, after, null)).toEqual({ row: after.tenders[0], seq: 1 });
  });

  it('counts each change, so the same row named twice running is shown twice', () => {
    const one = baskets([row(0, { quantity: '1 adet' })], []);
    const two = baskets([row(0, { quantity: '2 adet' })], []);
    const three = baskets([row(0, { quantity: '3 adet' })], []);

    const first = lastEntered(one, two, null);
    expect(lastEntered(two, three, first)?.seq).toBe(2);
  });

  it('keeps the last one through a change that entered nothing — a removal', () => {
    const shown = { row: row(1), seq: 4 };

    expect(lastEntered(baskets([row(0), row(1)], []), baskets([row(0)], []), shown)).toBe(shown);
  });
});

describe('tender row names', () => {
  it('names metal or counter cash by what it is — its kind would only say it twice', () => {
    // "Gram Altın · 14K Gram Altın" and "Sarrafiye · Eski Tam" on a phone's fiş left the coin to
    // the truncation.
    const [row] = toTenderRows([tender({ label: 'Eski Tam' })], context());

    expect([row.label, row.sublabel]).toEqual(['Eski Tam', null]);
  });

  it('names a card or a wire by the instrument, then the account it went to', () => {
    const [row] = toTenderRows(
      [
        tender({
          tenderKind: 'CreditCard',
          currency: 'TRY',
          goldCoinId: null,
          quantity: 1_000,
          price: 1,
          bankAccountLabel: 'Kuveyt Türk POS',
          label: 'Türk Lirası',
        }),
      ],
      context(),
    );

    expect([row.label, row.sublabel]).toEqual(['sale.tenderKind.CreditCard', 'Kuveyt Türk POS']);
  });
});
