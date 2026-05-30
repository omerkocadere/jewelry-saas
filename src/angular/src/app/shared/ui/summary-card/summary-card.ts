import { Component, computed, input } from '@angular/core';
import { TAILWIND_COLORS, TailwindColor } from '@shared/types';

export interface SummaryCardData {
  title: string;
  value: number;
  subtitle?: string;
  /** When true, renders the subtitle inline to the right of the value instead of below it. */
  inlineSubtitle?: boolean;
  badge?: {
    value: number;
    label: string;
  };
  icon: string;
  iconColor: TailwindColor;
}

/**
 * Reusable summary card component for dashboard statistics
 * Displays a metric with an icon, value, and optional growth indicator
 */
@Component({
  selector: 'app-summary-card',
  imports: [],
  templateUrl: './summary-card.html',
})
export class SummaryCard {
  data = input.required<SummaryCardData>();

  readonly colors = computed(() => TAILWIND_COLORS[this.data().iconColor]);

  readonly iconClasses = computed(
    () =>
      `w-9 h-9 sm:w-10 sm:h-10 rounded-xl flex items-center justify-center shrink-0 ml-2 self-center ${this.colors().icon}`,
  );
}
