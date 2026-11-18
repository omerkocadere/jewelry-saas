import { describe, expect, it } from 'vitest';
import { rateLinesOf } from './rate-lines';

/** How old the rate some money was divided by is, as the line under it prints that. */
describe('rateLinesOf', () => {
  // Local wall-clock times, because "the same day" is the jeweler's day, not UTC's.
  const now = new Date(2026, 8, 17, 15, 0);

  it('prints only the time for a rate read today', () => {
    const asOf = new Date(2026, 8, 17, 14, 32).toISOString();

    expect(rateLinesOf([{ currency: 'TRY', price: 7000, asOf, source: 'Feed' }], now)).toEqual([
      { currency: 'TRY', price: 7000, asOf, source: 'Feed', timeFormat: 'HH:mm' },
    ]);
  });

  it('adds the date to a rate read on another day, so a stale quote cannot pass for today', () => {
    const asOf = new Date(2026, 8, 12, 17, 59).toISOString();
    const [rate] = rateLinesOf([{ currency: 'USD', price: 200, asOf, source: 'Feed' }], now);

    expect(rate.timeFormat).toBe('dd.MM HH:mm');
  });

  it('prints no time for a rate nobody stamped', () => {
    const [rate] = rateLinesOf(
      [{ currency: 'TRY', price: 7000, asOf: null, source: 'Entered' }],
      now,
    );

    expect(rate.asOf).toBeNull();
    expect(rate.timeFormat).toBeNull();
  });

  // The line has to be able to tell the two apart: a quote is as old as its stamp, while a tenant's
  // own figure outranks the feed and stays in force until somebody changes it.
  it('carries which board answered, so a tenant figure cannot read as a quote', () => {
    const asOf = new Date(2026, 8, 17, 9, 15).toISOString();
    const [rate] = rateLinesOf([{ currency: 'TRY', price: 6800, asOf, source: 'Tenant' }], now);

    expect(rate.source).toBe('Tenant');
    expect(rate.timeFormat).toBe('HH:mm');
  });
});
