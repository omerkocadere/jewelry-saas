import { Component, computed, input } from '@angular/core';
import { TAILWIND_CARD_BG_CLASSES, TAILWIND_COLOR_CLASSES, TailwindColor } from '@shared/types';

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

  /**
   * Computed icon classes based on color
   * Cached via computed signal - only recalculates when data() changes
   */
  readonly iconContainerClasses = computed(() => {
    const base =
      'w-10 h-10 sm:w-12 sm:h-12 rounded-xl flex items-center justify-center shrink-0 ml-3 ';
    const color = this.data().iconColor;
    const colorClasses = TAILWIND_COLOR_CLASSES[color];

    return `${base}${colorClasses}`;
  });

  readonly cardClasses = computed(() => {
    const color = this.data().iconColor;
    const bgClasses = TAILWIND_CARD_BG_CLASSES[color];

    return `h-full rounded-xl shadow-sm border p-4 sm:p-5 hover:shadow-md transition-shadow ${bgClasses}`;
  });
}
