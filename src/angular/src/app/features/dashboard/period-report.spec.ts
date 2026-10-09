import type { PeriodBreakdownRowDto, SalesMonthDto, SalesPeriodStartsDto } from '@core/api/models';
import {
  changeAgainst,
  comparedWhileRunning,
  monthPairs,
  paceTrend,
  periodReferences,
  periodRows,
  rankBreakdown,
  weekPair,
} from './period-report';
import { RATE_DAYS } from './pulse-metrics';
import { DailyPoint, toDayNumber } from './sales-calendar';

/** 2026-08-13, a Thursday — the same anchor `sales-calendar.spec.ts` uses. */
const STARTS: SalesPeriodStartsDto = { day: '2026-08-13', week: '2026-08-10', month: '2026-08-01' };

/** One day's trading, `count` pieces weighing as many grams of gold and sold for a thousand each. */
function sold(isoDate: string, count: number): DailyPoint {
  return { day: toDayNumber(isoDate), count, gold: count, silver: 0, revenue: count * 1000 };
}

describe('periodReferences', () => {
  it('sets today beside yesterday and beside the same weekday a week ago', () => {
    const points = [sold('2026-08-13', 9), sold('2026-08-12', 4), sold('2026-08-06', 7)];

    const [yesterday, sameWeekday] = periodReferences(points, 'day', STARTS);

    expect(yesterday.key).toBe('yesterday');
    expect(yesterday.totals.count).toBe(4);
    expect(sameWeekday.key).toBe('sameWeekday');
    expect(sameWeekday.totals.count).toBe(7);
    // The day the label names — "Geçen Perşembe" — travels with the figure.
    expect(sameWeekday.from).toBe(toDayNumber('2026-08-06'));
  });

  it('sets this week beside last week up to the same weekday, and beside all of it', () => {
    // Last week: Monday 3rd to Sunday 9th. Thursday is the 6th, so Friday's five are past the cut.
    const points = [sold('2026-08-03', 2), sold('2026-08-06', 3), sold('2026-08-07', 5)];

    const [toDate, whole] = periodReferences(points, 'week', STARTS);

    expect(toDate.key).toBe('lastWeekToDate');
    expect(toDate.totals.count).toBe(5);
    expect(whole.key).toBe('lastWeek');
    expect(whole.totals.count).toBe(10);
  });

  it('sets this month beside last month up to the same day, and beside all of it', () => {
    const points = [sold('2026-07-01', 1), sold('2026-07-13', 2), sold('2026-07-14', 4)];

    const [toDate, whole] = periodReferences(points, 'month', STARTS);

    expect(toDate.key).toBe('lastMonthToDate');
    expect(toDate.totals.count).toBe(3);
    expect(whole.key).toBe('lastMonth');
    expect(whole.totals.count).toBe(7);
  });

  it('never reads past the end of a shorter month', () => {
    // On March 31st, "the same day last month" would be February 31st. The cut stops at the 28th
    // instead of running three days into the month it is being compared against.
    const march: SalesPeriodStartsDto = {
      day: '2026-03-31',
      week: '2026-03-30',
      month: '2026-03-01',
    };
    const points = [sold('2026-02-28', 6), sold('2026-03-01', 50)];

    const [toDate, whole] = periodReferences(points, 'month', march);

    expect(toDate.totals.count).toBe(6);
    expect(whole.totals.count).toBe(6);
  });

  it('leaves the running period itself out of every reference', () => {
    const points = [sold('2026-08-13', 9), sold('2026-08-10', 9), sold('2026-08-01', 9)];

    for (const period of ['day', 'week', 'month'] as const) {
      for (const reference of periodReferences(points, period, STARTS)) {
        expect(reference.totals.count).toBe(0);
      }
    }
  });
});

describe('periodRows', () => {
  /** Thirty days of trading at two pieces a day, ending the day before `isoDate`. */
  function history(isoDate: string): DailyPoint[] {
    const from = toDayNumber(isoDate);

    return Array.from({ length: RATE_DAYS }, (_, index) => ({
      day: from - 1 - index,
      count: 2,
      gold: 2,
      silver: 0,
      revenue: 2000,
    }));
  }

  it('heads the table with today, then yesterday, the same weekday and a normal day', () => {
    const points = [...history('2026-08-13'), sold('2026-08-13', 9)];

    const rows = periodRows(points, 'day', STARTS);

    expect(rows.map((row) => row.key)).toEqual(['current', 'yesterday', 'sameWeekday', 'normal']);
    expect(rows.map((row) => row.totals?.count)).toEqual([9, 2, 2, 2]);
    expect(rows.map((row) => row.totals?.revenue)).toEqual([9000, 2000, 2000, 2000]);
  });

  it('says which days every line covers', () => {
    const today = toDayNumber('2026-08-13');
    const monday = toDayNumber('2026-08-10');

    const [current, toDate, whole, normal] = periodRows([], 'week', STARTS);

    expect(current.range).toEqual({ from: monday, to: today });
    // Last week, Monday to the same Thursday; then the whole of it.
    expect(toDate.range).toEqual({ from: monday - 7, to: today - 7 });
    expect(whole.range).toEqual({ from: monday - 7, to: monday - 1 });
    // The pace is measured over the thirty days before the period opened, never inside it.
    expect(normal.range).toEqual({ from: monday - RATE_DAYS, to: monday - 1 });
  });

  it('keeps a line that sold nothing, as noughts', () => {
    // Nothing yesterday and nothing a week ago: both lines stay, and each says so. A missing line
    // would leave the reader unable to tell an empty Wednesday from a comparison nobody made.
    const [, yesterday, sameWeekday] = periodRows([sold('2026-08-13', 4)], 'day', STARTS);

    expect(yesterday.totals).toEqual({ count: 0, gold: 0, silver: 0, revenue: 0 });
    expect(sameWeekday.totals).toEqual({ count: 0, gold: 0, silver: 0, revenue: 0 });
  });

  it('has no normal pace to show until thirty days of trading lie behind the period', () => {
    const young = [sold('2026-08-11', 3), sold('2026-08-13', 4)];

    expect(periodRows(young, 'day', STARTS).at(-1)?.totals).toBeNull();
  });

  it('scales the normal pace to the days the period has run', () => {
    // Four days into the week at two pieces a day is eight — not a whole week's fourteen, which
    // would read every Thursday as trailing.
    const normal = periodRows(history('2026-08-10'), 'week', STARTS).at(-1);

    expect(normal?.totals?.count).toBeCloseTo(8, 10);
    expect(normal?.totals?.revenue).toBeCloseTo(8000, 10);
  });
});

describe('changeAgainst', () => {
  const points = [sold('2026-08-13', 9), sold('2026-08-12', 6), sold('2026-08-06', 12)];

  it('measures the period so far against a line, in the metric asked for', () => {
    const [current, yesterday, sameWeekday] = periodRows(points, 'day', STARTS);

    // Nine against six is half as much again; nine against twelve is a quarter short.
    expect(changeAgainst(current.totals!, yesterday, 'count')).toBe(50);
    expect(changeAgainst(current.totals!, sameWeekday, 'revenue')).toBe(-25);
  });

  it('has nothing to say against a line that sold nothing', () => {
    // A rise from nought is not "+100%": it is a first sale, and the nought beside it says so.
    const [current, yesterday] = periodRows([sold('2026-08-13', 9)], 'day', STARTS);

    expect(changeAgainst(current.totals!, yesterday, 'count')).toBeNull();
  });

  it('never measures the period against itself, or against a pace not yet known', () => {
    const rows = periodRows(points, 'day', STARTS);
    const current = rows[0];
    const normal = rows[3];

    expect(changeAgainst(current.totals!, current, 'count')).toBeNull();
    // Three days of history: no thirty-day pace exists to stand beside.
    expect(normal.totals).toBeNull();
    expect(changeAgainst(current.totals!, normal, 'count')).toBeNull();
  });
});

describe('comparedWhileRunning', () => {
  it('holds every line of a day still open to the running rule', () => {
    const [current, ...lines] = periodRows([], 'day', STARTS);

    // Today is not over, so no comparison on it can be called a shortfall yet.
    for (const line of lines) expect(comparedWhileRunning(current, line, true)).toBe(true);
  });

  it('judges a day that has ended outright', () => {
    const [current, ...lines] = periodRows([], 'day', STARTS);

    // A whole day beside whole days: behind is behind.
    for (const line of lines) expect(comparedWhileRunning(current, line, false)).toBe(false);
  });

  it('still spares a part of a week set beside the whole of the one before', () => {
    // As of a Thursday that has ended: four days against last week's same four is a fair fight, and
    // so is four days against four days of normal pace. Four days against all seven is not — that
    // line reads behind until Sunday whatever the shop did.
    const [current, toDate, whole, normal] = periodRows([], 'week', STARTS);

    expect(comparedWhileRunning(current, toDate, false)).toBe(false);
    expect(comparedWhileRunning(current, normal, false)).toBe(false);
    expect(comparedWhileRunning(current, whole, false)).toBe(true);
  });

  it('judges a week against the whole of the one before once it is itself whole', () => {
    // Read as of its Sunday, the week is seven days against seven.
    const sunday: SalesPeriodStartsDto = {
      day: '2026-08-16',
      week: '2026-08-10',
      month: '2026-08-01',
    };
    const [current, , whole] = periodRows([], 'week', sunday);

    expect(comparedWhileRunning(current, whole, false)).toBe(false);
  });
});

describe('paceTrend', () => {
  /** `days` consecutive trading days ending the day before `isoDate`, `count` pieces each. */
  function stretch(isoDate: string, days: number, count: number): DailyPoint[] {
    const from = toDayNumber(isoDate);

    return Array.from({ length: days }, (_, index) => ({
      day: from - 1 - index,
      count,
      gold: count,
      silver: 0,
      revenue: count * 1000,
    }));
  }

  it('sets the normal pace beside the thirty days before it', () => {
    // Four a day for the last thirty days, ten a day for the thirty before: the pace itself has
    // fallen by sixty per cent — a different fact from how today stands against it.
    const points = [
      ...stretch('2026-08-13', RATE_DAYS, 4),
      ...stretch('2026-07-14', RATE_DAYS + 1, 10),
    ];
    const normal = periodRows(points, 'day', STARTS).at(-1)!;

    expect(paceTrend(points, normal, 'gold')).toBeCloseTo(-60, 10);
    expect(paceTrend(points, normal, 'count')).toBeCloseTo(-60, 10);
  });

  it('has no trend to show until the shop was trading when the earlier window opened', () => {
    // Thirty-one days of history: a normal pace exists, and nothing older exists to set it beside.
    const points = stretch('2026-08-13', RATE_DAYS + 1, 4);
    const normal = periodRows(points, 'day', STARTS).at(-1)!;

    expect(normal.totals).not.toBeNull();
    expect(paceTrend(points, normal, 'gold')).toBeNull();
  });

  it('has none where there is no normal pace at all', () => {
    const normal = periodRows([sold('2026-08-13', 4)], 'day', STARTS).at(-1)!;

    expect(paceTrend([sold('2026-08-13', 4)], normal, 'gold')).toBeNull();
  });
});

describe('weekPair', () => {
  it('lays this week out Monday to Sunday beside the week before', () => {
    const points = [
      sold('2026-08-10', 1), // Monday, this week
      sold('2026-08-13', 4), // today
      sold('2026-08-03', 2), // Monday, last week
      sold('2026-08-09', 8), // Sunday, last week
    ];

    const pair = weekPair(points, toDayNumber(STARTS.day));

    expect(pair.days).toHaveLength(7);
    expect(pair.days[0]).toBe(toDayNumber('2026-08-10'));
    expect(pair.current.map((d) => d.count)).toEqual([1, 0, 0, 4, 0, 0, 0]);
    expect(pair.previous.map((d) => d.count)).toEqual([2, 0, 0, 0, 0, 0, 8]);
  });
});

describe('monthPairs', () => {
  /** Twenty-four buckets ending August 2026, each selling its own index. */
  const monthly: SalesMonthDto[] = Array.from({ length: 24 }, (_, index) => ({
    year: 2024 + Math.floor((8 + index) / 12),
    month: ((8 + index) % 12) + 1,
    saleCount: index,
    fineValueGoldGrams: index,
    fineValueSilverGrams: 0,
    revenue: index * 1000,
  }));

  it('pairs each of the last months with the same month a year earlier', () => {
    const pair = monthPairs(monthly, 6);

    expect(pair.current.map((m) => m.saleCount)).toEqual([18, 19, 20, 21, 22, 23]);
    expect(pair.yearBefore.map((m) => m.saleCount)).toEqual([6, 7, 8, 9, 10, 11]);
    // Index-aligned: the same calendar month, twelve buckets apart.
    pair.current.forEach((month, index) => {
      expect(pair.yearBefore[index].month).toBe(month.month);
      expect(pair.yearBefore[index].year).toBe(month.year - 1);
    });
  });
});

describe('rankBreakdown', () => {
  function row(
    id: number,
    day: [count: number, gold: number, revenue?: number],
    month: [count: number, gold: number, revenue?: number] = day,
  ): PeriodBreakdownRowDto {
    const totals = ([count, gold, revenue = 0]: [number, number, number?]) => ({
      saleCount: count,
      fineValueGoldGrams: gold,
      fineValueSilverGrams: 0,
      revenue,
      weightGrams: 0,
    });

    return {
      id,
      isDeleted: false,
      label: `r${id}`,
      day: totals(day),
      week: totals(month),
      month: totals(month),
    };
  }

  it('ranks by the selected metric, heaviest first', () => {
    const lines = rankBreakdown([row(1, [5, 10]), row(2, [1, 40]), row(3, [3, 25])], 'day', 'gold');

    expect(lines.map((l) => l.row.id)).toEqual([2, 3, 1]);
  });

  it('reads the period it is asked for and no other', () => {
    const rows = [row(1, [1, 5], [9, 90]), row(2, [2, 8], [3, 30])];

    expect(rankBreakdown(rows, 'day', 'gold').map((l) => l.row.id)).toEqual([2, 1]);
    expect(rankBreakdown(rows, 'month', 'gold').map((l) => l.row.id)).toEqual([1, 2]);
    expect(rankBreakdown(rows, 'month', 'gold')[0].totals.count).toBe(9);
  });

  it('drops a row that sold nothing in the period', () => {
    // Sold this month and not today: a row on the month list, and no row at all on today's.
    const rows = [row(1, [0, 0], [4, 12]), row(2, [2, 6])];

    expect(rankBreakdown(rows, 'day', 'count').map((l) => l.row.id)).toEqual([2]);
    expect(rankBreakdown(rows, 'month', 'count').map((l) => l.row.id)).toEqual([1, 2]);
  });

  it('breaks a tie on the other reading rather than on server order', () => {
    const lines = rankBreakdown([row(1, [4, 10]), row(2, [4, 90])], 'day', 'count');

    expect(lines.map((l) => l.row.id)).toEqual([2, 1]);
  });

  it("gives each row its share of the period's total in that metric", () => {
    const lines = rankBreakdown([row(1, [1, 30]), row(2, [1, 10])], 'day', 'gold');

    expect(lines.map((l) => l.share)).toEqual([75, 25]);
  });

  it('keeps a piece that weighs nothing on the list, with no share to its name', () => {
    // A watch under the has-gold metric: sold, so it is on the list; weightless, so it carries none
    // of the grams — and a period that sold only watches divides by nothing.
    const withGold = rankBreakdown([row(1, [2, 0]), row(2, [1, 10])], 'day', 'gold');

    expect(withGold.map((l) => l.row.id)).toEqual([2, 1]);
    expect(withGold[1].share).toBe(0);

    const watchesOnly = rankBreakdown([row(1, [2, 0])], 'day', 'gold');

    expect(watchesOnly).toHaveLength(1);
    expect(watchesOnly[0].share).toBe(0);
  });

  it('ranks by what the rows sold for, and shares out the money', () => {
    // The watch weighs nothing and sold for the most: under revenue it leads, where under has gold
    // it was last with no share at all.
    const lines = rankBreakdown(
      [row(1, [1, 12, 30_000]), row(2, [1, 0, 90_000])],
      'day',
      'revenue',
    );

    expect(lines.map((l) => l.row.id)).toEqual([2, 1]);
    expect(lines.map((l) => l.share)).toEqual([75, 25]);
    expect(lines[0].totals.revenue).toBe(90_000);
  });

  it('falls back on the piece count where nothing was sold in the report currency', () => {
    const lines = rankBreakdown([row(1, [2, 5, 0]), row(2, [6, 1, 0])], 'day', 'revenue');

    expect(lines.map((l) => l.row.id)).toEqual([2, 1]);
    expect(lines.map((l) => l.share)).toEqual([0, 0]);
  });
});
