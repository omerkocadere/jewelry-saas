import { DecimalPipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import { GRAM_DIGITS_INFO } from '@shared/pipes/gram.pipe';
import { TAILWIND_COLORS, TailwindColor } from '@shared/types';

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
  iconColor: TailwindColor;
}

/**
 * Reusable summary card component for dashboard statistics
 * Displays a metric with an icon, value, and optional secondary line
 */
@Component({
  selector: 'app-summary-card',
  imports: [DecimalPipe],
  templateUrl: './summary-card.html',
})
export class SummaryCard {
  data = input.required<SummaryCardData>();

  readonly colors = computed(() => TAILWIND_COLORS[this.data().iconColor]);

  readonly valueFormat = computed(() => VALUE_FORMATS[this.data().valueKind ?? 'count']);

  /** Badges carry a count regardless of what the card's own value measures. */
  protected readonly badgeFormat = VALUE_FORMATS.count;

  readonly iconClasses = computed(
    () =>
      `w-9 h-9 sm:w-10 sm:h-10 rounded-xl flex items-center justify-center shrink-0 ml-2 self-center ${this.colors().icon}`,
  );
}
