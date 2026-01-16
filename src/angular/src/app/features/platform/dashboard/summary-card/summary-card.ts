import { Component, input } from '@angular/core';
import { CommonModule } from '@angular/common';

export interface SummaryCardData {
  title: string;
  value: number;
  subtitle?: string;
  badge?: {
    value: number;
    label: string;
  };
  icon: string;
  iconColor: 'emerald' | 'sky' | 'amber' | 'violet' | 'red' | 'slate' | 'blue' | 'cyan';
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
   * Maps icon color to Tailwind CSS classes
   */
  getIconClasses(): string {
    const colorMap = {
      emerald: 'bg-emerald-100 text-emerald-600',
      sky: 'bg-sky-100 text-sky-600',
      amber: 'bg-amber-100 text-amber-600',
      violet: 'bg-violet-100 text-violet-600',
      red: 'bg-red-100 text-red-600',
      slate: 'bg-slate-100 text-slate-600',
      cyan: 'bg-cyan-100 text-cyan-600',
      blue: 'bg-blue-100 text-blue-600',
    };
    return colorMap[this.data().iconColor];
  }
}
