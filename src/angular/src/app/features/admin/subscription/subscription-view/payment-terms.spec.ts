import { describe, expect, it } from 'vitest';
import { leastAmountOf, maxPeriodCountOf, periodProjection } from './payment-terms';

/** A subscription whose next period starts on 21 July 2026. */
const terms = (billingCycle: 'Monthly' | 'Yearly') => ({
  billingCycle,
  nextPeriodStartDate: '2026-07-21',
});

/** A day as the preview prints it, without the clock: the dates are local midnights. */
const day = (date: Date) =>
  `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;

/**
 * What the payment form shows beside its button for the figures in its two boxes. Those boxes refuse a
 * figure outside their bounds and leave it as typed — so what reads them is handed a count of 0, a
 * count of 99, and an empty box, none of which a box that moved its figure to the bound ever held.
 */
describe('a subscription payment', () => {
  describe('the period it would open', () => {
    it('runs from the server’s start date for the months paid, to the day before the next', () => {
      const projection = periodProjection({ periodCount: 3, amount: 300 }, terms('Monthly'));

      expect(projection).toMatchObject({ periodCount: 3, perMonth: 100 });
      expect(day(projection!.startDate)).toBe('2026-07-21');
      expect(day(projection!.newEndDate)).toBe('2026-10-20');
    });

    it('counts a yearly period as twelve months, in the end date and in the monthly figure', () => {
      const projection = periodProjection({ periodCount: 2, amount: 2_400 }, terms('Yearly'));

      expect(day(projection!.newEndDate)).toBe('2028-07-20');
      expect(projection!.perMonth).toBe(100);
    });

    it('is drawn for a tenant that pays nothing: twelve months, at nothing a month', () => {
      const projection = periodProjection({ periodCount: 12, amount: 0 }, terms('Monthly'));

      expect(projection).toMatchObject({ periodCount: 12, perMonth: 0 });
      expect(day(projection!.newEndDate)).toBe('2027-07-20');
    });

    it('shows how long before it is said how much: the dates, and no monthly figure yet', () => {
      const projection = periodProjection({ periodCount: 12, amount: null }, terms('Monthly'));

      expect(day(projection!.newEndDate)).toBe('2027-07-20');
      expect(projection!.perMonth).toBeNull();
    });

    it.each([
      ['one month', 'Monthly', 1],
      ['thirty-six months', 'Monthly', 36],
      ['three years', 'Yearly', 3],
    ] as const)('is drawn for the bound itself: %s', (_, cycle, periodCount) => {
      expect(periodProjection({ periodCount, amount: 500 }, terms(cycle))).not.toBeNull();
    });

    it.each([
      ['a count of 0', 'Monthly', 0],
      ['99 months, over the most a payment opens', 'Monthly', 99],
      ['four years, over the most a payment opens', 'Yearly', 4],
      ['an empty box', 'Monthly', null],
    ] as const)('is none for %s', (_, cycle, periodCount) => {
      expect(periodProjection({ periodCount, amount: 500 }, terms(cycle))).toBeNull();
    });
  });

  it('may be for nothing when it opens a period, and for no less than 1 when it adds to one', () => {
    expect(leastAmountOf(false)).toBe(0);
    expect(leastAmountOf(true)).toBe(1);
  });

  it('may open three years, counted in the subscription’s own cycle', () => {
    expect(maxPeriodCountOf('Monthly')).toBe(36);
    expect(maxPeriodCountOf('Yearly')).toBe(3);
  });
});
