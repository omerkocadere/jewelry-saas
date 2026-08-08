import { DecimalPipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import { GRAM_DIGITS_INFO } from '@shared/pipes/gram.pipe';
import { StatAccent } from '../stat-card/stat-accent';
import { StatCard } from '../stat-card/stat-card';
import { StatIcon } from '../stat-card/stat-icon';

/** `DecimalPipe` digitsInfo per kind — precision lives here so callers declare intent, not encoding. */
const VALUE_FORMATS = { count: '1.0-0', weight: GRAM_DIGITS_INFO } as const;

export interface SummaryCardData {
  title: string;
  value: number;
  /** What `value` measures. Drives display precision; defaults to a whole-number count. */
  valueKind?: keyof typeof VALUE_FORMATS;
  subtitle?: string;
  badge?: {
    value: number;
    label: string;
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

  protected readonly valueFormat = computed(() => VALUE_FORMATS[this.data().valueKind ?? 'count']);

  /** Badges carry a count regardless of what the card's own value measures. */
  protected readonly badgeFormat = VALUE_FORMATS.count;
}
