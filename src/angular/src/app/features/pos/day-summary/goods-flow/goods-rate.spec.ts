import type { GoodsRowDto, GoodsSideDto } from '@core/api/models';
import { describe, expect, it } from 'vitest';
import { effectiveHasRate } from './goods-rate';

/**
 * The average has rate one side of the day changed hands at — and the silver trap under it.
 *
 * <p>The shop's own two fişler are the worked example throughout: a 22K ring given for ₺42.000 on
 * 4,626 has, and 10 g of 24K scrap taken in for ₺60.000 on 9,950 has, on a ₺7.000 day.</p>
 */

/**
 * One side of the day. The side's own totals are summed from the rows rather than passed in, exactly
 * as the server folds them — so a test cannot accidentally hand the function a side whose heading
 * disagrees with the rows under it, which is the one shape it must never have to cope with.
 */
function side(...rows: Partial<GoodsRowDto>[]): GoodsSideDto {
  const full = rows.map(
    (row) =>
      ({ kind: 'ScrapGold', lineCount: 1, amount: 0, pureGoldGrams: 0, ...row }) as GoodsRowDto,
  );

  return {
    amount: full.reduce((sum, r) => sum + r.amount, 0),
    pureGoldGrams: full.reduce((sum, r) => sum + r.pureGoldGrams, 0),
    rows: full,
  } as GoodsSideDto;
}

describe('the average has rate on one side of the day', () => {
  it('divides the money by the metal', () => {
    // ₺60.000 for 9,950 has — bought a thousand lira under a ₺7.000 market.
    expect(effectiveHasRate(side({ amount: 60_000, pureGoldGrams: 9.95 }))).toBeCloseTo(6030.15, 2);
  });

  it('reads a sold piece above the market, because it carries workmanship and margin', () => {
    expect(effectiveHasRate(side({ amount: 42_000, pureGoldGrams: 4.626 }))).toBeCloseTo(
      9079.12,
      2,
    );
  });

  it('leaves silver out of both halves of the division', () => {
    // Silver holds no gold, so its money must not ride on the gold rows' grams. Counting it would
    // quote this side at 102.000 ÷ 9,950 = ₺10.251 — a has rate invented by a gümüş sale.
    const mixed = side(
      { kind: 'ScrapGold', amount: 60_000, pureGoldGrams: 9.95 },
      { kind: 'ScrapSilver', amount: 42_000, pureGoldGrams: 0 },
    );

    expect(effectiveHasRate(mixed)).toBeCloseTo(6030.15, 2);
  });

  it('weights the average by metal, not by line count', () => {
    // 60.000 + 7.000 over 9,950 + 1,000 grams. A plain mean of the two rates would say ₺6.515.
    const two = side({ amount: 60_000, pureGoldGrams: 9.95 }, { amount: 7000, pureGoldGrams: 1 });

    expect(effectiveHasRate(two)).toBeCloseTo(67_000 / 10.95, 2);
  });

  it('has no rate on a silver-only side rather than dividing by nothing', () => {
    expect(effectiveHasRate(side({ kind: 'ScrapSilver', amount: 42_000 }))).toBeNull();
  });

  it('has no rate on a side nothing crossed', () => {
    expect(effectiveHasRate(side())).toBeNull();
  });
});
