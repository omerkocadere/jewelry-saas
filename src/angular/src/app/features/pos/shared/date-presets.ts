import { endOfMonth, endOfWeek, startOfMonth, startOfWeek } from 'date-fns';

/**
 * The windows a shop owner actually asks for, on any screen that reads a period.
 *
 * <p>"Custom" is not a period — it is the absence of one, and the pair of dates the user picked
 * stands in its place. Keeping it in the same union is what lets the selector, the query and the
 * reset be one signal rather than a preset plus a flag that can disagree with it.</p>
 *
 * <p><b>A screen may offer fewer, never more.</b> The fiş list adds an "all time" of its own, which
 * is not a window at all and so cannot be a member here: every value in this union resolves to a
 * pair of dates, and that is what {@link rangeOf} promises its callers.</p>
 */
export type DatePreset = 'today' | 'week' | 'month' | 'custom';

export interface DayRange {
  readonly from: Date;
  readonly to: Date;
}

/**
 * What a preset resolves to, from the day the question is asked.
 *
 * <p><b>Weeks start on Monday.</b> `date-fns` defaults to Sunday, which would put Saturday — the
 * busiest day on a jeweler's counter — at the far end of one week and the near end of the next
 * depending on when you looked. The shop's week is the working week.</p>
 *
 * <p>Both ends are inclusive calendar days, matching the backend's own filter: `From` is anchored at
 * midnight UTC and `To` is taken to the end of that day. A month-to-date question therefore asks for
 * the whole month and simply has no fişler in its future half.</p>
 */
export function rangeOf(preset: DatePreset, today: Date, custom: DayRange): DayRange {
  switch (preset) {
    case 'today':
      return { from: today, to: today };
    case 'week':
      return {
        from: startOfWeek(today, { weekStartsOn: 1 }),
        to: endOfWeek(today, { weekStartsOn: 1 }),
      };
    case 'month':
      return { from: startOfMonth(today), to: endOfMonth(today) };
    default:
      return custom;
  }
}
