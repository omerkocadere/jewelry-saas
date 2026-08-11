import { DecimalPipe, formatNumber } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import { GRAM_DIGITS_INFO } from '@shared/pipes/gram.pipe';
import { StatAccent } from '../stat-card/stat-accent';
import { StatCard } from '../stat-card/stat-card';
import { StatIcon } from '../stat-card/stat-icon';

/** `DecimalPipe` digitsInfo per kind — precision lives here so callers declare intent, not encoding. */
const VALUE_FORMATS = { count: '1.0-0', weight: GRAM_DIGITS_INFO } as const;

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
  /** What `value` measures. Drives display precision; defaults to a whole-number count. */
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

/** The dashboard metric tile: a number with its icon, over {@link StatCard}'s accent-tinted shell. */
@Component({
  selector: 'app-summary-card',
  imports: [DecimalPipe, StatCard, StatIcon],
  templateUrl: './summary-card.html',
})
export class SummaryCard {
  readonly data = input.required<SummaryCardData>();

  private readonly locale = inject(LOCALE_ID);

  protected readonly valueFormat = computed(() => VALUE_FORMATS[this.data().valueKind ?? 'count']);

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
