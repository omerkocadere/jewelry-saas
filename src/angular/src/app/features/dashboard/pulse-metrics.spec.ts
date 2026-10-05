import {
  expectedForPeriod,
  RATE_DAYS,
  rankTotals,
  rateAtGrain,
  sellingRate,
} from './pulse-metrics';
import { toDayNumber } from './sales-calendar';

/** 2026-08-13, a Thursday — the same anchor `sales-calendar.spec.ts` uses. */
const THURSDAY = toDayNumber('2026-08-13');

/** `n` consecutive trading days ending `endingDaysAgo` before today, one sale each. */
function run(length: number, endingDaysAgo: number, count = 1) {
  return Array.from({ length }, (_, index) => ({
    day: THURSDAY - endingDaysAgo - index,
    count,
    gold: 0,
    silver: 0,
    revenue: 0,
  }));
}

describe('expectedForPeriod', () => {
  /** Thirty days of trading at 10 a day, all of it before `from`. */
  function history(from: number, perDay = 10) {
    return run(RATE_DAYS + 1, THURSDAY - from + 1, perDay);
  }

  it('is the daily rate at day grain — the figure the rate tile prints', () => {
    const points = history(THURSDAY);
    const period = { from: THURSDAY, to: THURSDAY };
    const tile = rateAtGrain(sellingRate(points, THURSDAY).current, 'day', 'count');

    // 300 over the thirty completed days, so a normal day is 10 -- and so is the tile.
    expect(expectedForPeriod(points, period)?.count).toBeCloseTo(10, 10);
    expect(expectedForPeriod(points, period)?.count).toBeCloseTo(tile, 10);
  });

  it('grows with the days elapsed', () => {
    // A steady shop is judged against as many normal days as it has traded this period -- never
    // against the calendar month, which read every February 7% low and every August 3% high.
    for (const elapsed of [7, 13, 28]) {
      const from = THURSDAY - elapsed + 1;
      const expected = expectedForPeriod(history(from), { from, to: THURSDAY });

      expect(expected?.count).toBeCloseTo(elapsed * 10, 10);
    }
  });

  it('never counts the period it is judging', () => {
    // Sales inside the period must not raise the bar they are measured against: by the 31st the
    // trailing thirty days ARE this month, and a month that collapsed reported a gain.
    const from = THURSDAY - 29;
    const points = [...history(from), ...run(30, 0, 999)];

    const expected = expectedForPeriod(points, { from, to: THURSDAY });

    expect(expected?.count).toBeCloseTo(300, 10);
  });

  it('is null until the shop was already trading when the window opened', () => {
    // Three days old with six sales: dividing them by thirty reported +900% on an ordinary day.
    const young = expectedForPeriod(run(3, 1, 2), { from: THURSDAY, to: THURSDAY });

    expect(young).toBeNull();
  });

  it('counts a shop that opened on the first day of the window', () => {
    // The boundary the guard above must not swallow: thirty days of trading starting exactly when
    // the window opens is a full baseline, not the stub the guard exists to reject.
    const points = run(RATE_DAYS, 1, 10);

    expect(points.at(-1)?.day).toBe(THURSDAY - RATE_DAYS);
    expect(expectedForPeriod(points, { from: THURSDAY, to: THURSDAY })?.count).toBeCloseTo(10, 10);
  });
});

describe('sellingRate', () => {
  it('measures both windows against completed days, never today', () => {
    const points = [...run(1, 0, 99), ...run(1, 1, 5), ...run(1, RATE_DAYS + 1, 7)];

    const rate = sellingRate(points, THURSDAY);

    expect(rate.current.count).toBe(5);
    expect(rate.previous.count).toBe(7);
  });

  it('divides a young shop by the whole window rather than by its own age', () => {
    // Three days old, six sales. Dividing by three would headline "Aylık hız 60 adet".
    const rate = sellingRate(run(3, 1, 2), THURSDAY);

    expect(rate.current.count).toBe(6);
    expect(rateAtGrain(rate.current, 'month', 'count')).toBe(6);
  });

  it('refuses the comparison while the earlier window predates the first sale', () => {
    expect(sellingRate(run(35, 0), THURSDAY).comparable).toBe(false);
  });

  it('offers the comparison once the shop was trading when the earlier window opened', () => {
    expect(sellingRate(run(RATE_DAYS * 2 + 1, 0), THURSDAY).comparable).toBe(true);
  });
});

describe('rateAtGrain', () => {
  // A month of trading: 3,700 g of pure gold across 60 pieces.
  const current = { count: 60, gold: 3700, silver: 0, revenue: 0 };

  it('leaves the monthly reading as the window total', () => {
    expect(rateAtGrain(current, 'month', 'gold')).toBe(3700);
  });

  it('divides the same measurement down to a day and a week', () => {
    expect(rateAtGrain(current, 'day', 'gold')).toBeCloseTo(123.33, 2);
    expect(rateAtGrain(current, 'week', 'gold')).toBeCloseTo(863.33, 2);
  });

  it('keeps a piece count fractional rather than rounding a rate into existence', () => {
    expect(rateAtGrain(current, 'day', 'count')).toBe(2);
    expect(rateAtGrain({ count: 20, gold: 0, silver: 0, revenue: 0 }, 'day', 'count')).toBeCloseTo(
      0.667,
      3,
    );
  });

  it('scales every grain the same way, so a percentage between two windows is unchanged', () => {
    const previous = { count: 50, gold: 4000, silver: 0, revenue: 0 };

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
    const [value, tie] = rankTotals({ count: 4, gold: 30, silver: 2, revenue: 0 }, 'count');

    expect(value).toBe(4);
    expect(tie).toBe(30);
  });

  it('breaks a weight tie on the piece count', () => {
    expect(rankTotals({ count: 6, gold: 30, silver: 0, revenue: 0 }, 'gold')).toEqual([30, 6]);
  });

  it('ranks on what the row sold for, and breaks that tie on the piece count too', () => {
    expect(rankTotals({ count: 3, gold: 0, silver: 0, revenue: 90_000 }, 'revenue')).toEqual([
      90_000, 3,
    ]);
  });
});
