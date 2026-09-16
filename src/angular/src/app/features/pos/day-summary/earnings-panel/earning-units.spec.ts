import type { ProfitRankRowDto } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import { describe, expect, it } from 'vitest';
import { earningTiles, rankByUnit, unitName } from './earning-units';

/**
 * The day's earnings, one unit at a time — the figures of the profit report's own fixture: a week
 * with has altın 0,073, has gümüş 5,000, €100 and ₺300.
 */
const t = ((key: string) => key) as TranslateFn;

const row = (
  id: number,
  label: string,
  saleCount: number,
  profits: ProfitRankRowDto['profits'],
): ProfitRankRowDto => ({ id, label, saleCount, profits });

describe('earningTiles', () => {
  it('draws one tile per unit, the two metals first', () => {
    const tiles = earningTiles([
      { unit: 'TRY', amount: 300 },
      { unit: 'EUR', amount: 100 },
      { unit: 'PureSilverGram', amount: 5 },
      { unit: 'PureGoldGram', amount: 0.073 },
    ]);

    expect(tiles.map((tile) => tile.unit)).toEqual([
      'PureGoldGram',
      'PureSilverGram',
      'EUR',
      'TRY',
    ]);
  });

  it('colours a loss and a gain, and leaves a nought plain', () => {
    const tiles = earningTiles([
      { unit: 'PureGoldGram', amount: -0.132 },
      { unit: 'EUR', amount: 100 },
      { unit: 'TRY', amount: 0 },
    ]);

    expect(tiles.map((tile) => tile.color)).toEqual(['error', 'success', 'neutral']);
  });
});

describe('unitName', () => {
  it('names a metal in words and a currency by its symbol', () => {
    expect(unitName('PureGoldGram', t)).toBe('reports.profit.unit.PureGoldGram');
    expect(unitName('EUR', t)).toBe('€');
  });
});

describe('rankByUnit', () => {
  const ayse = row(1, 'Ayşe', 2, [
    { unit: 'PureGoldGram', amount: 0.054 },
    { unit: 'EUR', amount: 100 },
  ]);
  const mehmet = row(2, 'Mehmet', 5, [{ unit: 'PureGoldGram', amount: 0.398 }]);
  const zeynep = row(3, 'Zeynep', 1, [{ unit: 'PureSilverGram', amount: 5 }]);

  it('ranks by what each earned in the unit asked about, most first', () => {
    const ranked = rankByUnit([ayse, mehmet, zeynep], 'PureGoldGram');

    expect(ranked.map((r) => [r.row.label, r.amount])).toEqual([
      ['Mehmet', 0.398],
      ['Ayşe', 0.054],
    ]);
  });

  it('leaves out whoever earned nothing in that unit rather than ranking a nought', () => {
    expect(rankByUnit([ayse, mehmet, zeynep], 'EUR').map((r) => r.row.label)).toEqual(['Ayşe']);
  });

  it('puts the busier of two equal earners first', () => {
    const quiet = row(4, 'Quiet', 1, [{ unit: 'TRY', amount: 50 }]);
    const busy = row(5, 'Busy', 9, [{ unit: 'TRY', amount: 50 }]);

    expect(rankByUnit([quiet, busy], 'TRY').map((r) => r.row.label)).toEqual(['Busy', 'Quiet']);
  });
});
