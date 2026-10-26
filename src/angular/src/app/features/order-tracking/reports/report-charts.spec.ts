import type {
  ReportDayDto,
  ReportFiguresDto,
  ReportHourDto,
  ReportPaymentDto,
} from '@core/api/models';
import { describe, expect, it } from 'vitest';
import {
  averageBasket,
  bucketWaiting,
  comparable,
  comparesWhileRunning,
  calendarWeeks,
  change,
  foldTop,
  foldWeeks,
  hourGrid,
  lossRate,
  rangeTooLong,
  share,
  trendGrain,
} from './report-charts';

const day = (iso: string, web = 0, whatsApp = 0, revenue = 0): ReportDayDto => ({
  day: iso,
  webOrders: web,
  whatsAppOrders: whatsApp,
  revenue,
  lastYearOrders: 0,
  lastYearRevenue: 0,
});

const days = (count: number): ReportDayDto[] =>
  Array.from({ length: count }, (_, i) =>
    day(new Date(Date.UTC(2026, 0, 1 + i)).toISOString().slice(0, 10), 1),
  );

describe('bucketWaiting', () => {
  it('sums the open orders into the seven waiting buckets, the last one open-ended', () => {
    expect(
      bucketWaiting([
        { days: 0, orders: 2 },
        { days: 9, orders: 1 },
        { days: 30, orders: 4 },
      ]).map((b) => b.value),
    ).toEqual([2, 0, 0, 0, 1, 0, 4]);
  });

  it('names each bucket by its edges', () => {
    expect(bucketWaiting([]).map((b) => [b.from, b.to])).toEqual([
      [0, 1],
      [2, 3],
      [4, 5],
      [6, 7],
      [8, 10],
      [11, 14],
      [15, null],
    ]);
  });
});

describe('trendGrain and foldWeeks', () => {
  it('draws days up to 62 of them, weeks beyond', () => {
    expect(trendGrain(days(62))).toBe('day');
    expect(trendGrain(days(63))).toBe('week');
  });

  it('folds a Sunday into the week of its Monday', () => {
    const folded = foldWeeks([
      day('2026-10-19', 1, 0, 100),
      day('2026-10-25', 2, 1, 300),
      day('2026-10-26', 5, 0, 50),
    ]);

    expect(folded.map((w) => [w.day, w.webOrders, w.whatsAppOrders, w.revenue])).toEqual([
      ['2026-10-19', 3, 1, 400],
      ['2026-10-26', 5, 0, 50],
    ]);
  });
});

describe('hourGrid', () => {
  const hours: ReportHourDto[] = [
    { channel: 'Web', isoWeekday: 2, hour: 22, orders: 3 },
    { channel: 'WhatsApp', isoWeekday: 2, hour: 22, orders: 1 },
    { channel: 'WhatsApp', isoWeekday: 7, hour: 0, orders: 2 },
  ];

  it('is seven weekdays of twenty-four hours, zero-filled', () => {
    const grid = hourGrid([], 'all');

    expect(grid).toHaveLength(7);
    expect(grid.every((row) => row.length === 24 && row.every((cell) => cell === 0))).toBe(true);
  });

  it('adds both channels for all, and keeps one when asked', () => {
    expect(hourGrid(hours, 'all')[1][22]).toBe(4);
    expect(hourGrid(hours, 'Web')[1][22]).toBe(3);
    expect(hourGrid(hours, 'WhatsApp')[6][0]).toBe(2);
    expect(hourGrid(hours, 'Web')[6][0]).toBe(0);
  });
});

describe('calendarWeeks', () => {
  it('lays 52 whole weeks ending with the week of today, Monday first', () => {
    const grid = calendarWeeks([{ day: '2026-10-26', orders: 3 }], '2026-10-26');

    expect(grid.weekStarts.at(-1)).toBe('2026-10-26');
    expect(grid.weekStarts[0]).toBe('2025-10-27');
    expect(grid.rows).toHaveLength(7);
    expect(grid.rows[0].at(-1)).toBe(3);
    expect(grid.rows[1].at(-1)).toBe(0);
  });
});

describe('ratios', () => {
  const figures = (over: Partial<ReportFiguresDto>): ReportFiguresDto => ({
    orders: 0,
    placed: 0,
    pieces: 0,
    revenue: 0,
    revenueOrders: 0,
    webOrders: 0,
    whatsAppOrders: 0,
    webRevenue: 0,
    whatsAppRevenue: 0,
    cancelled: 0,
    returned: 0,
    resends: 0,
    repairs: 0,
    averageShipDays: null,
    ...over,
  });

  it('reads nothing where the whole is zero, never NaN', () => {
    expect(share(1, 0)).toBeNull();
    expect(averageBasket(figures({ revenue: 0, revenueOrders: 0 }))).toBeNull();
    expect(change(5, 0)).toBeNull();
  });

  it('gives a share as a percentage and a basket as ciro per order', () => {
    expect(share(1, 4)).toBe(25);
    expect(averageBasket(figures({ revenue: 3000, revenueOrders: 2 }))).toBe(1500);
    expect(change(15, 10)).toBe(50);
  });

  it('measures a payment method’s loss against the new sales whose outcome is known', () => {
    const payment = (over: Partial<ReportPaymentDto>): ReportPaymentDto => ({
      method: 'CashOnDelivery',
      orders: 0,
      revenue: 0,
      cancelled: 0,
      returned: 0,
      settled: 0,
      ...over,
    });

    // 10 taken, 4 of them settled — 1 cancelled, 1 back, 2 delivered; 6 still on their way say nothing yet.
    expect(lossRate(payment({ orders: 9, cancelled: 1, returned: 1, settled: 4 }))).toBe(50);
    expect(lossRate(payment({ orders: 3 }))).toBeNull();
  });
});

describe('foldTop', () => {
  it('keeps the first rows and sums the rest into one', () => {
    expect(
      foldTop(
        [
          { label: 'a', value: 5 },
          { label: 'b', value: 3 },
          { label: 'c', value: 2 },
          { label: 'd', value: 1 },
        ],
        2,
        'Diğer',
      ),
    ).toEqual([
      { label: 'a', value: 5 },
      { label: 'b', value: 3 },
      { label: 'Diğer', value: 3 },
    ]);
  });

  it('adds no extra row when everything fits', () => {
    expect(foldTop([{ label: 'a', value: 1 }], 2, 'Diğer')).toEqual([{ label: 'a', value: 1 }]);
  });
});

describe('comparable', () => {
  it('compares only with a window the records fully cover', () => {
    expect(comparable('2026-09-24', '2026-09-24')).toBe(true);
    expect(comparable('2026-09-24', '2026-08-28')).toBe(false);
    expect(comparable(null, '2026-10-01')).toBe(false);
  });
});

describe('comparesWhileRunning', () => {
  it('holds back a fall only while today is a large part of a window that ends today', () => {
    expect(comparesWhileRunning(7, true)).toBe(true);
    expect(comparesWhileRunning(30, true)).toBe(false);
    expect(comparesWhileRunning(7, false)).toBe(false);
  });
});

describe('rangeTooLong', () => {
  it('refuses a range past the server’s 400 days before asking', () => {
    expect(rangeTooLong(new Date(2025, 0, 1), new Date(2026, 1, 4))).toBe(false);
    expect(rangeTooLong(new Date(2025, 0, 1), new Date(2026, 1, 5))).toBe(true);
  });
});
