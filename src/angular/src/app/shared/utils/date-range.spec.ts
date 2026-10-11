import { formatDay, parseDay } from './date-range';

describe('a day and its Date', () => {
  it('hands a calendar the same calendar day, whatever zone the reader is in', () => {
    // A picker works in the reader's own zone and a report in UTC days. What crosses between them
    // is the calendar date and nothing else: the 3rd stays the 3rd in both directions.
    const picked = parseDay('2026-10-03');

    expect([picked.getFullYear(), picked.getMonth() + 1, picked.getDate()]).toEqual([2026, 10, 3]);
    // Midnight on the reader's own clock — not UTC midnight, which is another hour of the day here.
    expect([picked.getHours(), picked.getMinutes()]).toEqual([0, 0]);
    expect(formatDay(picked)).toBe('2026-10-03');
  });

  it('reads a date picked late in the evening as the day on its face', () => {
    expect(formatDay(new Date(2026, 9, 3, 23, 59))).toBe('2026-10-03');
  });

  it('has no day to say for a date nobody picked', () => {
    expect(formatDay(null)).toBeUndefined();
    expect(formatDay(undefined)).toBeUndefined();
  });
});
