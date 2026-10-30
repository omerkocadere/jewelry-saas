import { formatDay, msUntilTenantMidnight, parseDay, tenantDayOf } from './date-range';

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

  it("reads a day stored as the tenant's midnight as the tenant's day, whatever zone the reader is in", () => {
    // 22.10 00:00 in Istanbul is 21:00 the evening before at UTC — still the 22nd for the tenant.
    expect(tenantDayOf('2026-10-22T00:00:00+03:00')).toBe('2026-10-22');
    expect(tenantDayOf('2026-10-21T21:00:00Z')).toBe('2026-10-22');
    expect(tenantDayOf('2026-10-22T20:59:00Z')).toBe('2026-10-22');
  });

  it("counts down to the tenant's midnight, not the reader's", () => {
    // 23:59:30 in Istanbul is 20:59:30 at UTC: thirty seconds to the tenant's midnight, wherever the reader sits.
    expect(msUntilTenantMidnight(new Date('2026-10-22T20:59:30Z'))).toBe(30_000);
    // The turn itself is a whole day away again.
    expect(msUntilTenantMidnight(new Date('2026-10-22T21:00:00Z'))).toBe(24 * 60 * 60 * 1000);
    // 09:00 at UTC is noon in Istanbul: twelve hours to go.
    expect(msUntilTenantMidnight(new Date('2026-10-22T09:00:00Z'))).toBe(12 * 60 * 60 * 1000);
  });
});
