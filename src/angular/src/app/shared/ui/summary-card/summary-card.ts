import { Component, computed, input } from '@angular/core';
import { TAILWIND_COLOR_CLASSES, TailwindColor } from '@shared/types';

export interface SummaryCardData {
  title: string;
  value: number;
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
 * Displays a metric with an icon, value, and optional growth indicator
 */
@Component({
  selector: 'app-summary-card',
  standalone: true,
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
}
