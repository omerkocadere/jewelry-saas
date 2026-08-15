import { DecimalPipe, formatNumber } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import { injectT } from '@core/i18n';
import { GRAM_DIGITS_INFO } from '@shared/pipes/gram.pipe';
import { StatAccent } from '../stat-card/stat-accent';
import { StatCard } from '../stat-card/stat-card';
import { StatIcon } from '../stat-card/stat-icon';

/**
 * `DecimalPipe` digitsInfo per kind — precision lives here so callers declare intent, not encoding.
 *
 * **`count` and `rate` differ only in precision, and the split is the point.** A tally of things is
 * whole: "1.477", never "1.477,00", which reads as a measurement of something divisible. A rate is a
 * count divided by its window and is almost never whole — at day grain a shop selling twenty pieces
 * a month sells 0.67 a day, which `1.0-0` printed as a flat "1", a 49% overstatement written as an
 * exact figure. Two decimals rather than one so a fractional figure is spelled the way every gram on
 * the page is (`1.2-2`); one screen, one precision, whatever the unit.
 *
 * Widening `count` itself was tried first and reached too far: `SalesPanel`'s "Ortalama satış süresi"
 * tile takes the default kind and carries an unrounded server quotient, so it went from "23" to
 * "23,47" beside a ranking-table column printing the same quantity at `1.0-0`. A kind the two rate
 * tiles opt into leaves every other count exactly as it was.
 */
const VALUE_FORMATS = { count: '1.0-0', rate: '1.0-2', weight: GRAM_DIGITS_INFO } as const;

/** Keyed by `Math.sign`. A dash for no movement: "unchanged" is a third state, and an arrow always
 *  implies movement. */
const DELTA_ICONS: Record<number, string> = {
  [-1]: 'pi-arrow-down',
  0: 'pi-minus',
  1: 'pi-arrow-up',
};

const DELTA_SIGNS: Record<number, string> = { [-1]: '-', 0: '', 1: '+' };

export interface SummaryCardData {
  title: string;
  value: number;
  /**
   * What `value` measures. Drives display precision and the printed unit; defaults to a
   * whole-number count. Pick `rate` over `count` for anything divided by a window — see
   * {@link VALUE_FORMATS}.
   */
  valueKind?: keyof typeof VALUE_FORMATS;
  subtitle?: string;
  badge?: {
    value: number;
    label: string;
    /**
     * `'delta'` reads {@link value} as a signed percentage change and picks the arrow from its sign
     * — up, down, or a dash for no movement. The default `'count'` is a plain tally ("12 new this
     * week"), which is always an increase and always points up.
     */
    kind?: 'count' | 'delta';
  };
  icon: string;
  iconColor: StatAccent;
}

/**
 * A percentage-change badge, or `undefined` where there is no baseline to measure against — a jump
 * from zero is not "+100%", it is a first day.
 *
 * Beside the type it fills rather than in either caller: three card builders across two dashboard
 * components were each spelling out `{ value, label, kind: 'delta' }`, so the `kind` contract was
 * written three times and could drift from the component that reads it. Typed as the field, not as a
 * partial to spread — the spread form (`Pick<SummaryCardData, 'badge'> | object`) checked nothing on
 * its empty branch, so a misspelled key compiled into a card silently missing its badge.
 */
export function deltaBadge(change: number | null, label: string): SummaryCardData['badge'] {
  return change === null ? undefined : { value: change, label, kind: 'delta' };
}

/** The dashboard metric tile: a number with its icon, over {@link StatCard}'s accent-tinted shell. */
@Component({
  selector: 'app-summary-card',
  imports: [DecimalPipe, StatCard, StatIcon],
  templateUrl: './summary-card.html',
})
export class SummaryCard {
  readonly data = input.required<SummaryCardData>();

  private readonly locale = inject(LOCALE_ID);
  private readonly t = injectT();

  protected readonly valueFormat = computed(() => VALUE_FORMATS[this.data().valueKind ?? 'count']);

  /**
   * The unit printed after the figure, empty for a plain count.
   *
   * Decided here rather than passed in, because {@link SummaryCardData.valueKind} already names it:
   * `weight` means grams app-wide, and a caller free to label grams "adet" is a caller free to be
   * wrong. A count or a rate keeps no suffix — the card's own title says what is being counted and
   * over what, and "151 adet satılan" reads as a stutter where "1.149,74 gr" reads as a measurement.
   */
  protected readonly unit = computed(() =>
    this.data().valueKind === 'weight' ? this.t('common.gramUnit') : '',
  );

  /** A count only ever grows, so it keeps the up arrow it always had. */
  protected readonly badgeIcon = computed(() => {
    const badge = this.data().badge;

    return badge?.kind === 'delta' ? DELTA_ICONS[Math.sign(badge.value)] : 'pi-arrow-up';
  });

  /**
   * Built here rather than with `DecimalPipe`, which cannot prefix a sign. The magnitude is
   * formatted for the locale and the sign written in front of it, so the arrow and the number agree
   * instead of showing "-12" beside an up arrow.
   */
  protected readonly badgeText = computed(() => {
    const badge = this.data().badge;
    if (!badge) return '';

    const magnitude = formatNumber(Math.abs(badge.value), this.locale, VALUE_FORMATS.count);

    return badge.kind === 'delta'
      ? `${DELTA_SIGNS[Math.sign(badge.value)]}${magnitude}%`
      : magnitude;
  });
}
