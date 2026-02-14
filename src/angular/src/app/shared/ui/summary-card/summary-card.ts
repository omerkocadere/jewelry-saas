import { CommonModule } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import { TailwindColor } from '../../types/tailwind-color.types';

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
  imports: [CommonModule],
  templateUrl: './summary-card.html',
})
export class SummaryCard {
  data = input.required<SummaryCardData>();

  /**
   * Computed icon classes based on color
   * Cached via computed signal - only recalculates when data() changes
   */
  readonly iconClasses = computed(() => {
    const color = this.data().iconColor;
    return `bg-${color}-100 text-${color}-600`;
  });
}
