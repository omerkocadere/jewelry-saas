import { Component, computed, input } from '@angular/core';
import { ChartModule } from 'primeng/chart';
import ChartDataLabels from 'chartjs-plugin-datalabels';
import { TailwindColor } from '@shared/types';

export interface ChartDataPoint {
  label: string;
  value: number;
}

export interface ChartCardConfig {
  title: string;
  subtitle: string;
  data: ChartDataPoint[];
  color?: TailwindColor;
  type?: 'line' | 'bar' | 'doughnut' | 'pie';
  horizontal?: boolean;
}

// Tailwind v4 color palette (OKLCH format)
const COLORS: Record<string, { border: string; fill: string }> = {
  emerald: { border: 'oklch(0.646 0.165 163)', fill: 'oklch(0.646 0.165 163 / 0.1)' },
  amber: { border: 'oklch(0.746 0.150 79)', fill: 'oklch(0.746 0.150 79 / 0.1)' },
  sky: { border: 'oklch(0.713 0.131 230)', fill: 'oklch(0.713 0.131 230 / 0.1)' },
  violet: { border: 'oklch(0.619 0.233 293)', fill: 'oklch(0.619 0.233 293 / 0.1)' },
  red: { border: 'oklch(0.577 0.245 27)', fill: 'oklch(0.577 0.245 27 / 0.1)' },
  blue: { border: 'oklch(0.571 0.191 254)', fill: 'oklch(0.571 0.191 254 / 0.1)' },
  slate: { border: 'oklch(0.475 0.017 253)', fill: 'oklch(0.475 0.017 253 / 0.1)' },
  purple: { border: 'oklch(0.585 0.243 293)', fill: 'oklch(0.585 0.243 293 / 0.1)' },
  cyan: { border: 'oklch(0.718 0.139 201)', fill: 'oklch(0.718 0.139 201 / 0.1)' },
};

/**
 * Reusable chart card component
 * Supports line, bar, doughnut, and pie charts with optional horizontal orientation
 */
@Component({
  selector: 'app-chart-card',
  standalone: true,
  imports: [ChartModule],
  templateUrl: './chart-card.html',
})
export class ChartCard {
  config = input.required<ChartCardConfig>();

  readonly chartOptions = computed(() => {
    const cfg = this.config();
    const chartType = cfg.type ?? 'line';
    const isDoughnutOrPie = chartType === 'doughnut' || chartType === 'pie';

    const baseOptions = {
      maintainAspectRatio: false,
      plugins: {
        legend: {
          display: isDoughnutOrPie,
          position: 'bottom' as const,
          labels: {
            color: 'oklch(0.475 0.017 253)',
            usePointStyle: true,
            padding: 15,
          },
        },
        tooltip: {
          callbacks: {
            label: (context: { label?: string; parsed?: number; formattedValue?: string }) =>
              isDoughnutOrPie
                ? `${context.label || ''}: ${context.parsed || 0} adet`
                : context.formattedValue || '',
          },
        },
        datalabels: {
          display: isDoughnutOrPie,
          color: '#fff',
          font: { weight: 'bold' as const, size: 14 },
          formatter: (value: number) => (value > 0 ? value : ''),
        },
      },
    };

    if (chartType === 'doughnut' || chartType === 'pie') {
      return baseOptions;
    }

    return {
      ...baseOptions,
      indexAxis: cfg.horizontal ? 'y' : 'x',
      scales: {
        x: {
          ticks: { color: 'oklch(0.475 0.017 253)' },
          grid: { color: 'oklch(0.922 0.006 253)' },
        },
        y: {
          ticks: { color: 'oklch(0.475 0.017 253)', stepSize: 1 },
          grid: { color: 'oklch(0.922 0.006 253)' },
          beginAtZero: true,
        },
      },
    };
  });

  readonly chartData = computed(() => {
    const cfg = this.config();
    const chartType = cfg.type ?? 'line';
    const labels = cfg.data.map((item) => item.label);
    const values = cfg.data.map((item) => item.value);

    if (chartType === 'doughnut' || chartType === 'pie') {
      return {
        labels,
        datasets: [
          {
            data: values,
            backgroundColor: Object.values(COLORS).map((c) => c.border),
          },
        ],
      };
    }

    const color = cfg.color ?? 'cyan';
    const colorScheme = COLORS[color] ?? COLORS['cyan'];

    return {
      labels,
      datasets: [
        {
          data: values,
          fill: chartType === 'line',
          borderColor: colorScheme.border,
          backgroundColor: chartType === 'line' ? colorScheme.fill : colorScheme.border,
          tension: chartType === 'line' ? 0.4 : undefined,
          barThickness: chartType === 'bar' && cfg.horizontal ? 20 : undefined,
        },
      ],
    };
  });

  readonly chartPlugins = [ChartDataLabels];
}
