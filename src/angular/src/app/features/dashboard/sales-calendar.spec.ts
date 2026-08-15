import type { SalesDayDto, SalesHourDto, SalesPeriodStartsDto } from '@core/api/models';
import {
  calendarGrid,
  daysInMonth,
  densify,
  localHours,
  monthlyBuckets,
  percentChange,
  pulseWindow,
  salesPoints,
  startOfWeek,
  sumRange,
  toDayNumber,
  weekdayBuckets,
  weeklyBuckets,
} from './sales-calendar';

function day(date: string, count = 1, gold = 0, silver = 0): SalesDayDto {
  return { date, saleCount: count, pureGoldGrams: gold, pureSilverGrams: silver };
}

/** 2026-08-13 is a Thursday, so week arithmetic has to move backwards to reach Monday. */
const STARTS: SalesPeriodStartsDto = {
  day: '2026-08-13',
  week: '2026-08-10',
  month: '2026-08-01',
};

const THURSDAY = toDayNumber('2026-08-13');

describe('toDayNumber', () => {
  it('reads an ISO date as UTC, so a negative local offset cannot shift it a day earlier', () => {
    // The bug this guards: `new Date('2026-08-13').getDate()` is the 12th anywhere west of
    // Greenwich. Day numbers are offset-free by construction.
    expect(toDayNumber('2026-08-14') - toDayNumber('2026-08-13')).toBe(1);
    expect(toDayNumber('2026-01-01') - toDayNumber('2025-12-31')).toBe(1);
  });
});

describe('startOfWeek', () => {
  it.each([
    ['2026-08-10', '2026-08-10'], // Monday
    ['2026-08-13', '2026-08-10'], // Thursday
    ['2026-08-16', '2026-08-10'], // Sunday closes the week rather than opening one
    ['2026-08-17', '2026-08-17'], // next Monday
  ])('folds %s back to %s', (date, expected) => {
    expect(startOfWeek(toDayNumber(date))).toBe(toDayNumber(expected));
  });

  it('crosses the year boundary', () => {
    expect(startOfWeek(toDayNumber('2026-01-01'))).toBe(toDayNumber('2025-12-29'));
  });
});

describe('pulseWindow', () => {
  it('covers today alone, one day long', () => {
    expect(pulseWindow('day', STARTS)).toEqual({
      range: { from: THURSDAY, to: THURSDAY },
      periodDays: 1,
    });
  });

  it('covers the week to date, against a seven-day period', () => {
    // Monday-to-Thursday is four days of a seven-day week — the badge scales its baseline by that
    // share, which is what keeps a Wednesday from reporting a collapse every week.
    expect(pulseWindow('week', STARTS)).toEqual({
      range: { from: toDayNumber('2026-08-10'), to: toDayNumber('2026-08-13') },
      periodDays: 7,
    });
  });

  it('covers the month to date, against the length of that actual month', () => {
    expect(pulseWindow('month', STARTS)).toEqual({
      range: { from: toDayNumber('2026-08-01'), to: toDayNumber('2026-08-13') },
      periodDays: 31,
    });
  });
});

describe('daysInMonth', () => {
  it.each([
    ['2026-01-01', 31],
    ['2026-02-01', 28],
    ['2024-02-01', 29], // a leap year, which no fixed 30-day assumption survives
    ['2026-04-01', 30],
    ['2026-12-01', 31], // December has to reach into the next year to find its own length
  ])('%s has %i days', (monthStart, expected) => {
    expect(daysInMonth(toDayNumber(monthStart))).toBe(expected);
  });
});

describe('sumRange', () => {
  const points = salesPoints([
    day('2026-08-09', 5, 10), // the Sunday before — outside the week window
    day('2026-08-10', 3, 20),
    day('2026-08-13', 4, 30),
    day('2026-08-14', 9, 99), // tomorrow, from a clock-skewed sale
  ]);

  it('adds only the days inside the range, both bounds inclusive', () => {
    const { range } = pulseWindow('week', STARTS);

    expect(sumRange(points, range)).toEqual({ count: 7, gold: 50, silver: 0 });
  });

  it('is zero for a range the sparse series never reaches', () => {
    expect(sumRange(points, { from: toDayNumber('2026-01-01'), to: toDayNumber('2026-01-31') })).toEqual({
      count: 0,
      gold: 0,
      silver: 0,
    });
  });
});

describe('percentChange', () => {
  it('measures growth against the earlier window', () => {
    expect(percentChange(150, 100)).toBe(50);
    expect(percentChange(50, 100)).toBe(-50);
  });

  it('is null against an empty window, because a jump from zero is a first week and not +100%', () => {
    expect(percentChange(42, 0)).toBeNull();
  });
});

describe('densify', () => {
  it('zero-fills the gaps a sparse series leaves', () => {
    const points = salesPoints([day('2026-08-10', 3), day('2026-08-13', 4)]);

    const dense = densify(points, { from: toDayNumber('2026-08-10'), to: toDayNumber('2026-08-13') });

    expect(dense.map((p) => p.count)).toEqual([3, 0, 0, 4]);
  });

  it('is empty for an inverted range rather than throwing', () => {
    expect(densify([], { from: THURSDAY, to: THURSDAY - 5 })).toEqual([]);
  });
});

describe('weeklyBuckets', () => {
  it('returns every week zero-filled, oldest first, including the current partial one', () => {
    const points = salesPoints([day('2026-08-11', 4), day('2026-08-12', 2), day('2026-07-28', 6)]);

    const weeks = weeklyBuckets(points, THURSDAY, 4);

    expect(weeks.map((w) => w.start)).toEqual(
      ['2026-07-20', '2026-07-27', '2026-08-03', '2026-08-10'].map(toDayNumber),
    );
    // A week with no sales is a point on the baseline, not a gap.
    expect(weeks.map((w) => w.count)).toEqual([0, 6, 0, 6]);
  });

  it('drops days older than the window instead of folding them into the first bucket', () => {
    const points = salesPoints([day('2026-01-05', 99)]);

    expect(weeklyBuckets(points, THURSDAY, 4).reduce((sum, w) => sum + w.count, 0)).toBe(0);
  });
});

describe('monthlyBuckets', () => {
  it('returns every month zero-filled, oldest first, including the current partial one', () => {
    const points = salesPoints([day('2026-08-11', 4), day('2026-06-30', 9)]);

    const months = monthlyBuckets(points, THURSDAY, 4);

    expect(months.map((m) => m.start)).toEqual(
      ['2026-05-01', '2026-06-01', '2026-07-01', '2026-08-01'].map(toDayNumber),
    );
    expect(months.map((m) => m.count)).toEqual([0, 9, 0, 4]);
  });

  it('walks the calendar backwards, so February and a year boundary come out right', () => {
    const march = toDayNumber('2026-03-05');

    // Four months back from March reaches December of the previous year, not "March minus 120 days".
    expect(monthlyBuckets([], march, 4).map((m) => m.start)).toEqual(
      ['2025-12-01', '2026-01-01', '2026-02-01', '2026-03-01'].map(toDayNumber),
    );
  });

  it('drops months older than the window', () => {
    const points = salesPoints([day('2025-01-05', 99)]);

    expect(monthlyBuckets(points, THURSDAY, 4).reduce((sum, m) => sum + m.count, 0)).toBe(0);
  });
});

describe('weekdayBuckets', () => {
  it('totals by weekday, Monday first', () => {
    const points = salesPoints([
      day('2026-08-10', 1), // Monday
      day('2026-08-13', 5), // Thursday
      day('2026-08-06', 2), // the Thursday before
      day('2026-08-16', 7), // Sunday
    ]);

    const week = weekdayBuckets(points, { from: toDayNumber('2026-08-03'), to: toDayNumber('2026-08-16') });

    expect(week.map((d) => d.count)).toEqual([1, 0, 0, 7, 0, 0, 7]);
  });
});

describe('calendarGrid', () => {
  it('squares the window off to whole weeks so every column holds seven cells', () => {
    const grid = calendarGrid(salesPoints([day('2026-08-13', 4)]), THURSDAY, 28);

    expect(grid.rows).toHaveLength(7);
    grid.rows.forEach((row) => expect(row).toHaveLength(grid.weekStarts.length));

    // Thursday is weekday index 3, and the current week is the last column.
    expect(grid.rows[3].at(-1)!.count).toBe(4);
  });

  it('ends on the week containing today, with the days after it drawn as empty', () => {
    const grid = calendarGrid([], THURSDAY, 28);

    expect(grid.weekStarts.at(-1)).toBe(toDayNumber('2026-08-10'));
    // Friday, Saturday and Sunday of the current week have not happened yet.
    expect(grid.rows[6].at(-1)!.count).toBe(0);
  });
});

describe('localHours', () => {
  const hourly: SalesHourDto[] = [
    { hour: 6, saleCount: 10, pureGoldGrams: 1, pureSilverGrams: 0 },
    { hour: 22, saleCount: 4, pureGoldGrams: 2, pureSilverGrams: 0 },
  ];

  it('shifts UTC into the reader zone — Istanbul reads 06:00 UTC as 09:00', () => {
    // getTimezoneOffset() is minutes *behind* UTC, so UTC+3 reports -180.
    const hours = localHours(hourly, -180);

    expect(hours[9].count).toBe(10);
    expect(hours[6].count).toBe(0);
  });

  it('wraps around midnight in both directions', () => {
    expect(localHours(hourly, -180)[1].count).toBe(4); // 22:00 UTC + 3 = 01:00 next day
    expect(localHours(hourly, 300)[1].count).toBe(10); // 06:00 UTC − 5 = 01:00 (New York)
  });

  it('always returns 24 buckets, zero-filled', () => {
    const hours = localHours([], 0);

    expect(hours).toHaveLength(24);
    expect(hours.every((h) => h.count === 0)).toBe(true);
  });
});
