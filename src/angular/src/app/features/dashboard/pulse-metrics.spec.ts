import type { PulseLeaderRowDto } from '@core/api/models';
import {
  expectedSoFar,
  LeaderEntry,
  periodAverage,
  pickLeader,
  RATE_DAYS,
  rankTotals,
  rateAtGrain,
  sellingRate,
} from './pulse-metrics';
import { salesPoints, toDayNumber } from './sales-calendar';

/** 2026-08-13, a Thursday — the same anchor `sales-calendar.spec.ts` uses. */
const THURSDAY = toDayNumber('2026-08-13');

/** `n` consecutive trading days ending `endingDaysAgo` before today, one sale each. */
function run(length: number, endingDaysAgo: number, count = 1) {
  return Array.from({ length }, (_, index) => ({
    day: THURSDAY - endingDaysAgo - index,
    count,
    gold: 0,
    silver: 0,
  }));
}

describe('periodAverage', () => {
  it('is null before the shop has sold anything', () => {
    expect(periodAverage([], THURSDAY, 'day')).toBeNull();
  });

  it('excludes today, whose figure is the one being judged', () => {
    // Today alone. Averaging it into its own baseline would make every day exactly average.
    const points = salesPoints([
      { date: '2026-08-13', saleCount: 40, pureGoldGrams: 0, pureSilverGrams: 0 },
    ]);

    expect(periodAverage(points, THURSDAY, 'day')).toBeNull();
  });

  it('drops the leading empty stretch instead of averaging a shop into its own past', () => {
    // Four trading days, all in the last week — a shop that opened last week. Dividing by 365
    // would report a baseline of 0.01 sales a day and call every day a triumph.
    const points = run(4, 1, 3);

    expect(periodAverage(points, THURSDAY, 'day')).toEqual({ count: 3, gold: 0, silver: 0 });
  });

  it('counts a quiet stretch between trading days, which is a real quiet day', () => {
    // Sales 4 and 1 days ago; the two silent days between them are genuine zeros.
    const points = [...run(1, 4, 8), ...run(1, 1, 4)];

    // Four days from the first sale to yesterday: (8 + 0 + 0 + 4) / 4.
    expect(periodAverage(points, THURSDAY, 'day')?.count).toBe(3);
  });

  it('drops the current partial period at week and month grain', () => {
    // One sale in the current (partial) week, one in the completed week before it. Only the
    // completed week may set the baseline — otherwise a Monday would always look like a collapse.
    const points = [...run(1, 0, 50), ...run(1, 7, 10)];

    expect(periodAverage(points, THURSDAY, 'week')?.count).toBe(10);
  });
});

describe('expectedSoFar', () => {
  const average = { count: 31, gold: 620, silver: 0 };

  it('is null without a baseline', () => {
    expect(expectedSoFar(null, { range: { from: 0, to: 0 }, periodDays: 31 })).toBeNull();
  });

  it('scales the baseline by the elapsed share, so a mid-month reading is not a shortfall', () => {
    // The 13th of a 31-day month: 13 days of trading measured against a whole average month would
    // report a 57% collapse on the 13th of every month and a recovery on the 31st.
    const scaled = expectedSoFar(average, { range: { from: 0, to: 12 }, periodDays: 31 });

    expect(scaled?.count).toBeCloseTo(13, 10);
    expect(scaled?.gold).toBeCloseTo(260, 10);
  });

  it('never scales above a whole period, however the window is cut', () => {
    expect(expectedSoFar(average, { range: { from: 0, to: 40 }, periodDays: 31 })?.count).toBe(31);
  });
});

describe('sellingRate', () => {
  it('measures both windows against completed days, never today', () => {
    // A sale today must not enter the current window — it would read low all morning.
    const points = [...run(1, 0, 99), ...run(1, 1, 5), ...run(1, RATE_DAYS + 1, 7)];

    const rate = sellingRate(points, THURSDAY);

    expect(rate.current.count).toBe(5);
    expect(rate.previous.count).toBe(7);
  });

  it('refuses the comparison while the earlier window predates the first sale', () => {
    // A shop trading for five weeks: its "previous 30 days" is mostly a stub, and dividing by it
    // reports a triple-digit rise on a flat month.
    const young = sellingRate(run(35, 0), THURSDAY);

    expect(young.comparable).toBe(false);
  });

  it('offers the comparison once the shop was already trading when the earlier window opened', () => {
    const established = sellingRate(run(RATE_DAYS * 2 + 1, 0), THURSDAY);

    expect(established.comparable).toBe(true);
  });
});

describe('rateAtGrain', () => {
  // A month of trading: 3,700 g of pure gold across 60 pieces.
  const current = { count: 60, gold: 3700, silver: 0 };

  it('leaves the monthly reading as the window total', () => {
    expect(rateAtGrain(current, 'month', 'gold')).toBe(3700);
  });

  it('divides the same measurement down to a day and a week', () => {
    expect(rateAtGrain(current, 'day', 'gold')).toBeCloseTo(123.33, 2);
    expect(rateAtGrain(current, 'week', 'gold')).toBeCloseTo(863.33, 2);
  });

  it('keeps a piece count fractional rather than rounding a rate into existence', () => {
    // Two pieces a day, not "2" because it happens to divide — the card's own formatter is what
    // decides precision, and it must be handed the real quotient to do that.
    expect(rateAtGrain(current, 'day', 'count')).toBe(2);
    expect(rateAtGrain({ count: 20, gold: 0, silver: 0 }, 'day', 'count')).toBeCloseTo(0.667, 3);
  });

  it('scales every grain by the same factor, so the percentage between two windows is unchanged', () => {
    const previous = { count: 50, gold: 4000, silver: 0 };

    for (const period of ['day', 'week', 'month'] as const) {
      const ratio = rateAtGrain(current, period, 'gold') / rateAtGrain(previous, period, 'gold');

      expect(ratio).toBeCloseTo(3700 / 4000, 10);
    }
  });
});

describe('rankTotals', () => {
  it('ranks on the selected metric and breaks ties on the other reading', () => {
    // Two categories on four pieces each is an ordinary Tuesday; left to the count alone the winner
    // was whichever row the server listed first.
    const [value, tie] = rankTotals({ count: 4, gold: 30, silver: 2 }, 'count');

    expect(value).toBe(4);
    expect(tie).toBe(30);
  });

  it('breaks a weight tie on the piece count', () => {
    expect(rankTotals({ count: 6, gold: 30, silver: 0 }, 'gold')).toEqual([30, 6]);
  });
});

describe('pickLeader', () => {
  function entry(
    sellerId: number | null,
    categoryId: number,
    count: number,
    gold = 0,
    sellerName = `s${sellerId}`,
  ): LeaderEntry {
    const row: PulseLeaderRowDto = {
      sellerId,
      sellerName,
      categoryId,
      day: { saleCount: 0, pureGoldGrams: 0, pureSilverGrams: 0 },
      week: { saleCount: 0, pureGoldGrams: 0, pureSilverGrams: 0 },
      month: { saleCount: 0, pureGoldGrams: 0, pureSilverGrams: 0 },
    };

    return { row, totals: { count, gold, silver: 0 } };
  }

  it('is null when nothing sold in the period', () => {
    expect(pickLeader([entry(1, 5, 0)], (e) => e.row.categoryId, 'count')).toBeNull();
  });

  it('folds the grid along the chosen axis before ranking', () => {
    // Seller 1 sold 3 across two categories; seller 2 sold 4 in one. Ranked per-row, seller 2 leads;
    // folded by seller, seller 1 does — with a third row it would be 5 against 4.
    const rows = [entry(1, 5, 3), entry(1, 6, 2), entry(2, 5, 4)];

    const bySeller = pickLeader(rows, (e) => e.row.sellerId ?? -1, 'count');
    const byCategory = pickLeader(rows, (e) => e.row.categoryId, 'count');

    expect(bySeller?.key.sellerId).toBe(1);
    expect(bySeller?.total.count).toBe(5);
    // Category 5 carries both sellers' three and four.
    expect(byCategory?.key.categoryId).toBe(5);
    expect(byCategory?.total.count).toBe(7);
  });

  it('breaks a tie on the alternate reading rather than on server order', () => {
    const rows = [entry(1, 5, 4, 10), entry(2, 6, 4, 90)];

    expect(pickLeader(rows, (e) => e.row.categoryId, 'count')?.key.categoryId).toBe(6);
  });

  it('keeps two departed sellers apart when both have lost their id', () => {
    // Deleting a user is a hard delete against a SetNull FK, so every sale a departed employee made
    // keeps its snapshot name and loses its id. Folded on `sellerId ?? -1`, the two below summed to
    // one 7-piece total under one name — a month no employee worked, which then outranks the shop's
    // real leader on 5.
    const rows = [
      entry(null, 5, 4, 0, 'Ayşe'),
      entry(null, 6, 3, 0, 'Burak'),
      entry(9, 5, 5, 0, 'Cem'),
    ];

    const best = pickLeader(rows, (e) => e.row.sellerId ?? `name:${e.row.sellerName}`, 'count');

    expect(best?.key.sellerName).toBe('Cem');
    expect(best?.total.count).toBe(5);
  });

  it('still folds one seller across categories when the id is present', () => {
    const rows = [entry(1, 5, 3), entry(1, 6, 2), entry(2, 5, 4)];

    const best = pickLeader(rows, (e) => e.row.sellerId ?? `name:${e.row.sellerName}`, 'count');

    expect(best?.key.sellerId).toBe(1);
    expect(best?.total.count).toBe(5);
  });
});
