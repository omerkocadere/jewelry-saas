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

// Static color definitions for charts
const CHART_COLORS = {
  multiColor: [
    'rgb(16, 185, 129)', // emerald
    'rgb(6, 182, 212)', // cyan
    'rgb(245, 158, 11)', // amber
    'rgb(168, 85, 247)', // purple
    'rgb(239, 68, 68)', // red
    'rgb(59, 130, 246)', // blue
  ],
  emerald: { border: 'rgb(16, 185, 129)', fill: 'rgba(16, 185, 129, 0.2)' },
  cyan: { border: 'rgb(6, 182, 212)', fill: 'rgba(6, 182, 212, 0.2)' },
  amber: { border: 'rgb(245, 158, 11)', fill: 'rgba(245, 158, 11, 0.2)' },
  sky: { border: 'rgb(14, 165, 233)', fill: 'rgba(14, 165, 233, 0.2)' },
  violet: { border: 'rgb(139, 92, 246)', fill: 'rgba(139, 92, 246, 0.2)' },
  purple: { border: 'rgb(168, 85, 247)', fill: 'rgba(168, 85, 247, 0.2)' },
} as const;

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

    const options: any = {
      maintainAspectRatio: false,
      plugins: {
        legend: {
          display: isDoughnutOrPie,
          position: 'bottom',
          labels: {
            color: 'rgb(100, 116, 139)', // slate-500
            usePointStyle: true,
            padding: 15,
          },
        },
        tooltip: {
          callbacks: {
            label: (context: any) =>
              isDoughnutOrPie
                ? `${context.label || ''}: ${context.parsed || 0} adet`
                : context.formattedValue,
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

    if (chartType === 'line' || chartType === 'bar') {
      options.indexAxis = cfg.horizontal ? 'y' : 'x';
      options.scales = {
        x: {
          ticks: { color: 'rgb(100, 116, 139)' },
          grid: { color: 'rgb(226, 232, 240)' },
        },
        y: {
          ticks: { color: 'rgb(100, 116, 139)', stepSize: 1 },
          grid: { color: 'rgb(226, 232, 240)' },
          beginAtZero: true,
        },
      };
    }

    return options;
  });

  readonly chartData = computed(() => {
    const cfg = this.config();
    const chartType = cfg.type ?? 'line';
    const labels = cfg.data.map((item) => item.label);
    const values = cfg.data.map((item) => item.value);

    if (chartType === 'doughnut' || chartType === 'pie') {
      return {
        labels,
        datasets: [{ data: values, backgroundColor: CHART_COLORS.multiColor }],
      };
    }

    const colorKey = (cfg.color ?? 'cyan') as keyof typeof CHART_COLORS;
    const colorScheme = CHART_COLORS[colorKey] as { border: string; fill: string };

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
