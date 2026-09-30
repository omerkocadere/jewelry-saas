import type { PriceScreenAssetDto, PriceScreenRowDto } from '@core/api/models';
import { describe, expect, it } from 'vitest';
import {
  boardFigures,
  groupRows,
  isFeedSilent,
  isStale,
  priceMoves,
  rowLabel,
  sinceFormat,
  STALE_AFTER_MS,
} from './price-screen-rows';

function row(assetKey: string, overrides: Partial<PriceScreenRowDto> = {}): PriceScreenRowDto {
  const [kind] = assetKey.split(':');
  return {
    assetKey,
    kind: (
      {
        PURE: 'PureGold',
        BAR: 'GoldBar',
        SCRAP: 'ScrapGold',
        COIN: 'GoldCoin',
        SBAR: 'SilverBar',
        CASH: 'Cash',
      } as const
    )[kind as 'BAR'],
    purity: null,
    currency: null,
    coinCode: null,
    buy: 100,
    sell: 110,
    ...overrides,
  };
}

const t = (key: string, params?: Record<string, unknown>) =>
  params ? `${key}${JSON.stringify(params)}` : key;

describe('groupRows', () => {
  it('puts bars and scrap under gold, then coins, silver and notes, each in the order it came', () => {
    const groups = groupRows([
      row('CASH:USD'),
      row('COIN:3'),
      row('BAR:24'),
      row('SCRAP:22'),
      row('SBAR:999'),
      row('COIN:5'),
    ]);

    expect(groups.map((g) => [g.group, g.rows.map((r) => r.assetKey)])).toEqual([
      ['gold', ['BAR:24', 'SCRAP:22']],
      ['coins', ['COIN:3', 'COIN:5']],
      ['silver', ['SBAR:999']],
      ['currency', ['CASH:USD']],
    ]);
  });

  /** Has heads the gold section, as it heads every board — it is the rate the rest are priced off. */
  it('puts the has line under gold, ahead of the bars it came before', () => {
    const groups = groupRows([row('PURE:GOLD'), row('COIN:3'), row('BAR:24')]);

    expect(groups[0]).toEqual({ group: 'gold', rows: [row('PURE:GOLD'), row('BAR:24')] });
  });

  it('drops a group with nothing in it', () => {
    expect(groupRows([row('BAR:24')]).map((g) => g.group)).toEqual(['gold']);
  });

  /** The admin's checklist is the same board without prices, so it groups the same way. */
  it('groups anything that has a kind — the admin’s asset list too', () => {
    const assets: PriceScreenAssetDto[] = [
      { assetKey: 'CASH:USD', kind: 'Cash', purity: null, currency: 'USD', coinCode: null },
      { assetKey: 'BAR:24', kind: 'GoldBar', purity: '24K', currency: null, coinCode: null },
    ];

    const groups = groupRows(assets);

    expect(groups.map((g) => g.group)).toEqual(['gold', 'currency']);
    expect(groups[0].rows[0]).toBe(assets[1]);
  });
});

/** A feed gone quiet leaves every row unquoted; one live figure anywhere means it is still talking. */
describe('isFeedSilent', () => {
  it('is silent when no row has a price on either side', () => {
    expect(
      isFeedSilent([
        row('BAR:24', { buy: null, sell: null }),
        row('COIN:3', { buy: null, sell: null }),
      ]),
    ).toBe(true);
  });

  it('is not silent while any side of any row has a price', () => {
    expect(
      isFeedSilent([
        row('BAR:24', { buy: null, sell: null }),
        row('SBAR:999', { buy: null, sell: 88 }),
      ]),
    ).toBe(false);
  });

  /** A board the owner emptied is a choice, not an outage. */
  it('is not silent for a board with no rows', () => {
    expect(isFeedSilent([])).toBe(false);
  });
});

describe('sinceFormat', () => {
  it('gives the time alone for earlier the same Turkish day', () => {
    expect(
      sinceFormat(new Date(Date.UTC(2026, 8, 28, 6, 5)), new Date(Date.UTC(2026, 8, 28, 8, 0))),
    ).toBe('HH:mm');
  });

  it('adds the weekday for another Turkish day', () => {
    expect(
      sinceFormat(new Date(Date.UTC(2026, 8, 25, 20, 55)), new Date(Date.UTC(2026, 8, 28, 8, 0))),
    ).toBe('EEEE HH:mm');
  });

  /** 23:55 and 00:05 in Istanbul are the same UTC day but two shop days. */
  it('counts the day in Turkey, not in UTC', () => {
    expect(
      sinceFormat(new Date(Date.UTC(2026, 8, 28, 20, 55)), new Date(Date.UTC(2026, 8, 28, 21, 5))),
    ).toBe('EEEE HH:mm');
  });
});

describe('isStale', () => {
  it('is fresh within a minute of the last message', () => {
    expect(isStale(1_000, 1_000 + STALE_AFTER_MS)).toBe(false);
  });

  it('is stale after a minute of silence', () => {
    expect(isStale(0, STALE_AFTER_MS + 1)).toBe(true);
  });

  it('is stale before anything has arrived', () => {
    expect(isStale(null, 5)).toBe(true);
  });
});

describe('priceMoves', () => {
  it('marks each side up, down or still against the previous board', () => {
    const moves = priceMoves(
      [row('BAR:24', { buy: 100, sell: 110 }), row('COIN:3', { buy: 50, sell: 60 })],
      [row('BAR:24', { buy: 101, sell: 109 }), row('COIN:3', { buy: 50, sell: 60 })],
    );

    expect(moves.get('BAR:24')).toEqual({ buy: 1, sell: -1 });
    expect(moves.get('COIN:3')).toEqual({ buy: 0, sell: 0 });
  });

  it('says nothing moved on the first board, or for a price that was or became unquoted', () => {
    expect(priceMoves(null, [row('BAR:24')]).get('BAR:24')).toEqual({ buy: 0, sell: 0 });
    expect(
      priceMoves([row('BAR:24', { buy: null })], [row('BAR:24', { buy: 100, sell: null })]).get(
        'BAR:24',
      ),
    ).toEqual({ buy: 0, sell: 0 });
  });
});

describe('rowLabel', () => {
  /** A 24-karat bar is what every board calls "Gram Altın"; other bars and scrap go by their karat. */
  it('names a coin by its code, a note by its currency, and gold and silver as a board does', () => {
    expect(rowLabel(row('COIN:3', { coinCode: 'CEYREK_YENI' }), t)).toBe('goldCoin.CEYREK_YENI');
    expect(rowLabel(row('CASH:USD', { currency: 'USD' }), t)).toBe('settlementUnit.USD');
    expect(rowLabel(row('BAR:24', { purity: '24K' }), t)).toBe('priceScreen.row.gramGold');
    expect(rowLabel(row('BAR:22', { purity: '22K' }), t)).toBe(
      'priceScreen.row.goldBar{"karat":22}',
    );
    expect(rowLabel(row('SCRAP:22', { purity: '22K' }), t)).toBe(
      'priceScreen.row.scrapGold{"karat":22}',
    );
    expect(rowLabel(row('SBAR:999', { purity: '999' }), t)).toBe('priceScreen.row.silver');
    expect(rowLabel(row('PURE:GOLD'), t)).toBe('priceScreen.row.pureGold');
  });
});

describe('boardFigures', () => {
  const figure = boardFigures('en-US');

  /** A kur is quoted finer than a gram: a note keeps the places the counter rounds a unit price to. */
  it('writes gold at two places and a note at up to four', () => {
    expect(figure(row('BAR:24'), 6950.456)).toBe('6,950.46');
    expect(figure(row('CASH:USD'), 41.25376)).toBe('41.2538');
    expect(figure(row('CASH:USD'), 41.2)).toBe('41.20');
  });

  it('leaves an unquoted side empty, never a zero', () => {
    expect(figure(row('BAR:24'), null)).toBeNull();
  });
});
