import type { TranslateFn } from '@core/i18n';
import {
  endOfMonth,
  endOfWeek,
  endOfYear,
  startOfMonth,
  startOfWeek,
  startOfYear,
  subDays,
  subMonths,
  subYears,
} from 'date-fns';
import { formatDay } from './date-range';
import { labelledOptions } from './labelled-options';

/**
 * The windows an owner actually asks for, on any screen that reads a period.
 *
 * <p>"Custom" is not a period — it is the absence of one, and the pair of dates the user picked
 * stands in its place. Keeping it in the same union is what lets the selector, the query and the
 * reset be one signal rather than a preset plus a flag that can disagree with it.</p>
 *
 * <p><b>A screen may offer fewer, never more.</b> A list adds an "all time" ({@link ListPreset}),
 * which is not a window at all and so cannot be a member here: every value in this union resolves
 * to a pair of dates, and that is what {@link rangeOf} promises its callers.</p>
 */
export type DatePreset =
  'today' | 'last3Days' | 'week' | 'month' | 'lastMonth' | 'year' | 'lastYear' | 'custom';

/** What a list's period picker holds: a {@link DatePreset}, or everything there is. */
export type ListPreset = DatePreset | 'all';

export interface DayRange {
  readonly from: Date;
  readonly to: Date;
}

/**
 * What a preset resolves to, from the day the question is asked.
 *
 * <p><b>Weeks start on Monday.</b> `date-fns` defaults to Sunday, which would put Saturday — the
 * busiest day on a jeweler's counter — at the far end of one week and the near end of the next
 * depending on when you looked. The tenant's week is the working week.</p>
 *
 * <p>Both ends are inclusive calendar days, and only days: the endpoint each screen asks decides where a
 * day begins — midnight UTC for the counter's fişler (a tenant's UTC and local days hold the same ones),
 * midnight in Istanbul for the online orders, which arrive around the clock. Either way `To` runs to the
 * end of its day, so a month-to-date question asks for the whole month and simply has nothing in its
 * future half.</p>
 *
 * <p>`custom` is asked for only where the preset may be "custom" — a fixed window needs nothing but
 * the day it is counted from.</p>
 */
export function rangeOf(preset: Exclude<DatePreset, 'custom'>, today: Date): DayRange;
export function rangeOf(preset: DatePreset, today: Date, custom: DayRange): DayRange;
export function rangeOf(preset: DatePreset, today: Date, custom?: DayRange): DayRange {
  switch (preset) {
    case 'today':
      return { from: today, to: today };
    case 'last3Days':
      // Today and the two before it — the marketplace orders still being worked.
      return { from: subDays(today, 2), to: today };
    case 'week':
      return {
        from: startOfWeek(today, { weekStartsOn: 1 }),
        to: endOfWeek(today, { weekStartsOn: 1 }),
      };
    case 'month':
      return { from: startOfMonth(today), to: endOfMonth(today) };
    case 'lastMonth': {
      const last = subMonths(today, 1);
      return { from: startOfMonth(last), to: endOfMonth(last) };
    }
    case 'year':
      return { from: startOfYear(today), to: endOfYear(today) };
    case 'lastYear': {
      const last = subYears(today, 1);
      return { from: startOfYear(last), to: endOfYear(last) };
    }
    default:
      return custom ?? { from: today, to: today };
  }
}

/**
 * The dates a list's preset resolves to, spelled as an endpoint takes them — and nothing at all
 * for "all".
 *
 * <p><b>One spelling, for every list and for its export.</b> A jeweler who filters a list and
 * exports it must get the rows they were looking at, and two spellings of "this month" is how that
 * stops being true. Two lists each kept their own copy of this, line for line.</p>
 *
 * <p>"Custom" keeps its two dates raw rather than going through {@link rangeOf}, which needs both
 * ends. Here a missing end means no bound at all — picking a start and no finish asks for
 * everything since, which is what the two pickers have always done.</p>
 */
export function presetWindow(
  preset: ListPreset,
  from: Date | null | undefined,
  to: Date | null | undefined,
): { From?: string; To?: string } {
  if (preset === 'all') return {};
  if (preset === 'custom') return { From: formatDay(from), To: formatDay(to) };

  const today = new Date();
  const range = rangeOf(preset, today, { from: from ?? today, to: to ?? today });

  return { From: formatDay(range.from), To: formatDay(range.to) };
}

/** Where the presets' names are kept: the prefix this file alone spells. */
const PRESET_KEYS = 'datePreset';

/**
 * The presets a screen offers, labelled — the picker's options.
 *
 * <p><b>The `datePreset.` prefix lives here and nowhere else.</b> Two screens built this list by
 * hand, which put the key prefix in two files with nothing to catch a missed rename — the same
 * failure `settlementUnitOptions` was written to stop.</p>
 *
 * <p>Generic over the member type so a list can pass its own wider set ({@link ListPreset}): it
 * offers an "all time" that is not a window, so it cannot be a {@link DatePreset}, but it is
 * labelled from the same keys. {@link rangeOf}'s narrower contract is untouched.</p>
 */
export function datePresetOptions<T extends string>(
  presets: readonly T[],
  t: TranslateFn,
): { value: T; label: string }[] {
  return labelledOptions(t, presets, PRESET_KEYS);
}

/** One preset's name, as {@link datePresetOptions} labels it — for a summary that names the window shown. */
export function datePresetLabel(preset: string, t: TranslateFn): string {
  return t(`${PRESET_KEYS}.${preset}`);
}
