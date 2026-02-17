import { Component, computed, input } from '@angular/core';
import { ChartModule } from 'primeng/chart';
import ChartDataLabels from 'chartjs-plugin-datalabels';

export interface ChartDataPoint {
  label: string;
  value: number;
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

type ColorScheme = { border: string; fill: string };
type SupportedColor = Exclude<keyof typeof CHART_COLORS, 'multiColor'>;

function getColorScheme(color: string = 'cyan'): ColorScheme {
  if (color in CHART_COLORS && color !== 'multiColor') {
    return CHART_COLORS[color as SupportedColor];
  }
  return CHART_COLORS.cyan;
}

export interface ChartCardConfig {
  title: string;
  subtitle: string;
  data: ChartDataPoint[];
  color?: SupportedColor;
  type?: 'line' | 'bar' | 'doughnut' | 'pie';
  horizontal?: boolean;
}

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
            color: 'rgb(100, 116, 139)',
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
          ticks: { color: 'rgb(100, 116, 139)' },
          grid: { color: 'rgb(226, 232, 240)' },
        },
        y: {
          ticks: { color: 'rgb(100, 116, 139)', stepSize: 1 },
          grid: { color: 'rgb(226, 232, 240)' },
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
        datasets: [{ data: values, backgroundColor: CHART_COLORS.multiColor }],
      };
    }

    const colorScheme = getColorScheme(cfg.color);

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
