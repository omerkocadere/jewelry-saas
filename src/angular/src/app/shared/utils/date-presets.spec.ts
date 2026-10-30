import { rangeOf } from './date-presets';

/**
 * The preset windows, pinned on a known Thursday.
 *
 * <p>2026-08-27 is a Thursday, which is the useful day to test on: a Monday or a Sunday would agree
 * with either week convention and prove nothing.</p>
 */
describe('rangeOf', () => {
  const thursday = new Date(2026, 7, 27);
  const custom = { from: new Date(2026, 0, 1), to: new Date(2026, 0, 31) };

  it('today is a single day at both ends', () => {
    expect(rangeOf('today', thursday, custom)).toEqual({ from: thursday, to: thursday });
  });

  it('the week runs Monday to Sunday, not Sunday to Saturday', () => {
    const week = rangeOf('week', thursday, custom);

    // Saturday is the busiest day a jeweler has. A Sunday-start week splits the weekend across two
    // reports and the tenant can never see one of them whole.
    expect(week.from.getDate()).toBe(24);
    expect(week.to.getDate()).toBe(30);
  });

  it('the month is the whole month, not month-to-date', () => {
    const month = rangeOf('month', thursday, custom);

    // The future half simply holds no fişler. Clamping to today would make "this month" mean
    // something different every hour and break the comparison the report exists for.
    expect(month.from.getDate()).toBe(1);
    expect(month.to.getDate()).toBe(31);
  });

  it('the last three days are today and the two before it', () => {
    // Online orders are worked day by day: the three days are the ones still waiting to ship.
    const recent = rangeOf('last3Days', thursday, custom);

    expect(recent.from.getDate()).toBe(25);
    expect(recent.to).toEqual(thursday);
  });

  it('last month is the whole calendar month before this one', () => {
    const last = rangeOf('lastMonth', thursday, custom);

    expect(last.from).toEqual(new Date(2026, 6, 1));
    expect(last.to.getMonth()).toBe(6);
    expect(last.to.getDate()).toBe(31);
  });

  it('the year is the whole calendar year, and last year the one before', () => {
    const year = rangeOf('year', thursday, custom);
    const lastYear = rangeOf('lastYear', thursday, custom);

    expect([year.from, year.to.getMonth(), year.to.getDate()]).toEqual([
      new Date(2026, 0, 1),
      11,
      31,
    ]);
    expect([
      lastYear.from,
      lastYear.to.getFullYear(),
      lastYear.to.getMonth(),
      lastYear.to.getDate(),
    ]).toEqual([new Date(2025, 0, 1), 2025, 11, 31]);
  });

  it('custom hands back exactly what was picked', () => {
    expect(rangeOf('custom', thursday, custom)).toBe(custom);
  });
});
