import type { SalesDayDto, SalesHourDto, SalesPeriodStartsDto } from '@core/api/models';
import {
  calendarGrid,
  densify,
  heavierMetal,
  localHours,
  percentChange,
  pulseWindow,
  salesPoints,
  shelfPoints,
  startOfWeek,
  sumRange,
  toDayNumber,
  weekdayBuckets,
  weeklyBuckets,
  yearEarlier,
} from './sales-calendar';

/** A day of shelf pieces: everything it sold came off the shelf, unless a test says otherwise. */
function day(date: string, count = 1, gold = 0, silver = 0): SalesDayDto {
  return {
    date,
    saleCount: count,
    fineValueGoldGrams: gold,
    fineValueSilverGrams: silver,
    revenue: count * 1000,
    shelfSaleCount: count,
    shelfFineValueGoldGrams: gold,
    shelfFineValueSilverGrams: silver,
    otherCurrencySaleCount: 0,
  };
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
  it('covers today alone', () => {
    expect(pulseWindow('day', STARTS)).toEqual({ from: THURSDAY, to: THURSDAY });
  });

  it('covers the week to date, from the Monday the server cut', () => {
    expect(pulseWindow('week', STARTS)).toEqual({
      from: toDayNumber('2026-08-10'),
      to: toDayNumber('2026-08-13'),
    });
  });

  it('covers the month to date', () => {
    expect(pulseWindow('month', STARTS)).toEqual({
      from: toDayNumber('2026-08-01'),
      to: toDayNumber('2026-08-13'),
    });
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
    expect(sumRange(points, pulseWindow('week', STARTS))).toEqual({
      count: 7,
      gold: 50,
      silver: 0,
      // Revenue rides the same fold: three thousand on Monday, four on Thursday.
      revenue: 7000,
    });
  });

  it('is zero for a range the sparse series never reaches', () => {
    expect(
      sumRange(points, { from: toDayNumber('2026-01-01'), to: toDayNumber('2026-01-31') }),
    ).toEqual({
      count: 0,
      gold: 0,
      silver: 0,
      revenue: 0,
    });
  });
});

describe('yearEarlier', () => {
  it('is the same calendar date a year before', () => {
    expect(yearEarlier(toDayNumber('2026-10-11'))).toBe(toDayNumber('2025-10-11'));
    expect(yearEarlier(toDayNumber('2026-01-01'))).toBe(toDayNumber('2025-01-01'));
  });

  it('keeps a leap day inside its month instead of spilling into March', () => {
    expect(yearEarlier(toDayNumber('2028-02-29'))).toBe(toDayNumber('2027-02-28'));
  });
});

describe('shelfPoints', () => {
  it('reads what left the shelf, never what sold out of the drawer', () => {
    // A ring off the shelf and five pieces out of the drawer — two çeyrek among them. Six sales; one
    // of them was ever stock, and that is the one a day's intake can be set beside.
    const sold: SalesDayDto = {
      date: '2026-08-13',
      saleCount: 6,
      fineValueGoldGrams: 11.504,
      fineValueSilverGrams: 99.9,
      revenue: 75_000,
      shelfSaleCount: 1,
      shelfFineValueGoldGrams: 1.714,
      shelfFineValueSilverGrams: 0,
      otherCurrencySaleCount: 0,
    };

    expect(shelfPoints([sold])).toEqual([
      { day: THURSDAY, count: 1, gold: 1.714, silver: 0, revenue: 0 },
    ]);
    // The same day read as sales is all six.
    expect(salesPoints([sold])[0].count).toBe(6);
  });
});

describe('heavierMetal', () => {
  it('is the metal that weighs more', () => {
    expect(heavierMetal({ gold: 2, silver: 40 })).toBe('silver');
    expect(heavierMetal({ gold: 40, silver: 2 })).toBe('gold');
  });

  it('is gold on a tie, and where nothing was weighed at all', () => {
    expect(heavierMetal({ gold: 5, silver: 5 })).toBe('gold');
    expect(heavierMetal({ gold: 0, silver: 0 })).toBe('gold');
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
  it('zero-fills every day in the range, oldest first', () => {
    const points = salesPoints([day('2026-08-11', 4)]);

    const dense = densify(points, {
      from: toDayNumber('2026-08-10'),
      to: toDayNumber('2026-08-13'),
    });

    expect(dense.map((d) => d.count)).toEqual([0, 4, 0, 0]);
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

describe('weekdayBuckets', () => {
  it('totals by weekday, Monday first', () => {
    const points = salesPoints([
      day('2026-08-10', 1), // Monday
      day('2026-08-13', 5), // Thursday
      day('2026-08-06', 2), // the Thursday before
      day('2026-08-16', 7), // Sunday
    ]);

    const week = weekdayBuckets(points, {
      from: toDayNumber('2026-08-03'),
      to: toDayNumber('2026-08-16'),
    });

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
    { hour: 6, saleCount: 10, fineValueGoldGrams: 1, fineValueSilverGrams: 0 },
    { hour: 22, saleCount: 4, fineValueGoldGrams: 2, fineValueSilverGrams: 0 },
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
