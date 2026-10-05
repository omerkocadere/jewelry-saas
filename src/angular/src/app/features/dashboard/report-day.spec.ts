import { formatDate } from '@angular/common';
import {
  fromPickerDate,
  reportDay,
  shiftDay,
  toPickerDate,
  toUtcDate,
  utcToday,
} from './report-day';

describe('utcToday', () => {
  it('is the UTC calendar date, which is the day the server cuts its reports on', () => {
    // Half past one in Istanbul on the 6th is still the 5th in UTC — and still the 5th's report.
    expect(utcToday(new Date('2026-10-05T22:30:00Z'))).toBe('2026-10-05');
    expect(utcToday(new Date('2026-10-06T00:00:00Z'))).toBe('2026-10-06');
  });
});

describe('reportDay', () => {
  const TODAY = '2026-10-05';

  it('reads a day that has ended as that day', () => {
    expect(reportDay('2026-10-03', TODAY)).toBe('2026-10-03');
    expect(reportDay('2025-12-31', TODAY)).toBe('2025-12-31');
  });

  it('reads today, and a day that has not come, as live', () => {
    // Null is "the report as it stands now": there is no report as of tomorrow, and today asked for
    // by its date is still the day being written.
    expect(reportDay(TODAY, TODAY)).toBeNull();
    expect(reportDay('2026-10-06', TODAY)).toBeNull();
  });

  it('reads no day at all as live', () => {
    expect(reportDay(undefined, TODAY)).toBeNull();
    expect(reportDay('', TODAY)).toBeNull();
  });

  it('reads anything that is not a real date as live, rather than asking the server about it', () => {
    // The value arrives from the address bar, where anything can be typed.
    for (const junk of ['yesterday', '2026-13-01', '2026-02-30', '03.10.2026', '2026-10-3']) {
      expect(reportDay(junk, TODAY)).toBeNull();
    }
  });
});

describe('toUtcDate', () => {
  it('is the day’s own midnight in UTC, so it prints as that day', () => {
    expect(toUtcDate('2026-10-04').toISOString()).toBe('2026-10-04T00:00:00.000Z');
    expect(formatDate(toUtcDate('2026-10-04'), 'd MMMM, EEEE', 'en-US', 'UTC')).toBe(
      '4 October, Sunday',
    );
  });

  it('is what the bare string is not, east of Greenwich', () => {
    // Angular reads a date-only string as midnight in the reader's own zone. Printed in UTC — as
    // every day on this dashboard is — that is the evening before anywhere ahead of UTC: a page
    // headed "3 Ekim" over a report for the 4th. Only ever false where the zone is at or behind UTC.
    const ahead = new Date(2026, 9, 4).getTimezoneOffset() < 0;

    expect(formatDate('2026-10-04', 'd', 'en-US', 'UTC') === '4').toBe(!ahead);
    expect(formatDate(toUtcDate('2026-10-04'), 'd', 'en-US', 'UTC')).toBe('4');
  });
});

describe('shiftDay', () => {
  it('steps a day forwards and backwards across a month and a year', () => {
    expect(shiftDay('2026-10-01', -1)).toBe('2026-09-30');
    expect(shiftDay('2026-12-31', 1)).toBe('2027-01-01');
    expect(shiftDay('2026-03-01', -1)).toBe('2026-02-28');
  });
});

describe('the picker’s dates', () => {
  it('hands the calendar the same calendar day, whatever zone the reader is in', () => {
    // The picker works in the reader's own zone and the report in UTC days. What crosses between
    // them is the calendar date and nothing else: the 3rd stays the 3rd in both directions.
    const picked = toPickerDate('2026-10-03');

    expect([picked.getFullYear(), picked.getMonth() + 1, picked.getDate()]).toEqual([2026, 10, 3]);
    expect(fromPickerDate(picked)).toBe('2026-10-03');
  });

  it('reads a date picked late in the evening as the day on its face', () => {
    expect(fromPickerDate(new Date(2026, 9, 3, 23, 59))).toBe('2026-10-03');
  });
});
