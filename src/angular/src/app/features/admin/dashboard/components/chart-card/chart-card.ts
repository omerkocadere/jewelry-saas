import { Component, input, computed } from '@angular/core';
import { ChartModule } from 'primeng/chart';

export interface ChartDataset {
  month: string;
  count: number;
}

export interface ChartCardConfig {
  title: string;
  subtitle: string;
  data: ChartDataset[];
  color: 'emerald' | 'sky' | 'amber' | 'violet';
}

/**
 * Reusable chart card component with built-in configuration
 * Automatically applies PrimeNG theme colors and builds chart data
 */
@Component({
  selector: 'app-chart-card',
  standalone: true,
  imports: [ChartModule],
  templateUrl: './chart-card.html',
})
export class ChartCard {
  config = input.required<ChartCardConfig>();

  /**
   * Computed chart options with PrimeNG theme integration
   */
  readonly chartOptions = computed(() => {
    const documentStyle = getComputedStyle(document.documentElement);
    const textColorSecondary = documentStyle.getPropertyValue('--p-text-muted-color');
    const surfaceBorder = documentStyle.getPropertyValue('--p-content-border-color');

    return {
      maintainAspectRatio: false,
      plugins: {
        legend: {
          display: false,
        },
      },
      scales: {
        x: {
          ticks: {
            color: textColorSecondary,
          },
          grid: {
            color: surfaceBorder,
          },
        },
        y: {
          ticks: {
            color: textColorSecondary,
            stepSize: 1,
          },
          grid: {
            color: surfaceBorder,
          },
          beginAtZero: true,
        },
      },
    };
  });

  /**
   * Computed chart data with Tailwind v4 CSS variables
   */
  readonly chartData = computed(() => {
    const cfg = this.config();
    const documentStyle = getComputedStyle(document.documentElement);

    const colorVar = documentStyle.getPropertyValue(`--color-${cfg.color}-600`);
    const borderColor = `oklch(from ${colorVar} l c h)`;
    const backgroundColor = `oklch(from ${colorVar} l c h / 0.1)`;

    return {
      labels: cfg.data.map((m) => m.month),
      datasets: [
        {
          data: cfg.data.map((m) => m.count),
          fill: true,
          borderColor,
          backgroundColor,
          tension: 0.4,
        },
      ],
    };
  });
}
