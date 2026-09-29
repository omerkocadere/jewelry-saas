import { DatePipe } from '@angular/common';
import { describe, expect, it } from 'vitest';
import { nextTurkeyHour, turkeyDay, TV_DATE_OPTIONS } from './turkey-time';

/** Instants are built in UTC, so the tests read the same on a machine in any zone. */
describe('Turkey time', () => {
  it('turns the day at 21:00 UTC — midnight in Istanbul', () => {
    expect(turkeyDay(new Date(Date.UTC(2026, 8, 28, 20, 59)))).toBe('2026-09-28');
    expect(turkeyDay(new Date(Date.UTC(2026, 8, 28, 21, 0)))).toBe('2026-09-29');
  });

  it('formats a clock in Turkey whatever the device says', () => {
    const pipe = new DatePipe('en-US', null, TV_DATE_OPTIONS);
    expect(pipe.transform(Date.UTC(2026, 8, 28, 21, 5), 'HH:mm')).toBe('00:05');
  });

  it('finds the next 04:00 in Turkey', () => {
    const now = Date.UTC(2026, 8, 28, 22, 0); // 01:00 TR
    expect(nextTurkeyHour(now, 4)).toBe(Date.UTC(2026, 8, 29, 1, 0)); // 04:00 TR the same Turkish day

    const late = Date.UTC(2026, 8, 29, 2, 0); // 05:00 TR
    expect(nextTurkeyHour(late, 4)).toBe(Date.UTC(2026, 8, 30, 1, 0));
  });
});
