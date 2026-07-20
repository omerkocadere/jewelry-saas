import { formatNumber } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import { ThemeManager } from '@core/ui/theme-manager';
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
  /**
   * Localized unit appended to tooltip values (e.g. "adet", "pcs", "gr").
   * The caller supplies it because a chart cannot know what it is counting.
   */
  valueSuffix?: string;
}

/**
 * Reusable chart card component
 * Supports line, bar, doughnut, and pie charts with optional horizontal orientation
 * Uses PrimeNG CSS custom properties for consistent theming
 */
@Component({
  selector: 'app-chart-card',
  imports: [ChartModule],
  templateUrl: './chart-card.html',
})
export class ChartCard {
  config = input.required<ChartCardConfig>();

  private readonly locale = inject(LOCALE_ID);
  private readonly theme = inject(ThemeManager);

  /** Chart.js renders outside Angular's template, so DecimalPipe cannot reach it — format here instead. */
  private readonly format = (value: number) => formatNumber(value, this.locale, '1.0-2');

  /**
   * Chart.js wants resolved colour strings, not CSS variables, so the theme tokens have to be read
   * off the document. Reading `isDark()` first is what makes that read reactive — without it this
   * computed would cache the palette it saw on creation and the chart would stay in light colours
   * after a theme switch.
   */
  private readonly tokens = computed(() => {
    this.theme.isDark();
    return getComputedStyle(document.documentElement);
  });

  readonly chartOptions = computed(() => {
    const cfg = this.config();
    const chartType = cfg.type ?? 'line';
    const isDoughnutOrPie = chartType === 'doughnut' || chartType === 'pie';
    const doc = this.tokens();

    const baseOptions = {
      maintainAspectRatio: false,
      plugins: {
        legend: {
          display: isDoughnutOrPie,
          position: 'bottom' as const,
          labels: {
            color: doc.getPropertyValue('--p-text-color'),
            usePointStyle: true,
            padding: 15,
          },
        },
        tooltip: {
          callbacks: {
            label: (context: { label?: string; parsed?: number | { x: number; y: number } }) => {
              const raw = context.parsed;
              const value = typeof raw === 'number' ? raw : (raw?.[cfg.horizontal ? 'x' : 'y'] ?? 0);
              const suffix = cfg.valueSuffix ? ` ${cfg.valueSuffix}` : '';
              return isDoughnutOrPie
                ? `${context.label || ''}: ${this.format(value)}${suffix}`
                : `${this.format(value)}${suffix}`;
            },
          },
        },
        datalabels: {
          display: isDoughnutOrPie,
          color: '#fff',
          font: { weight: 'bold' as const, size: 14 },
          formatter: (value: number) => (value > 0 ? this.format(value) : ''),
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
          ticks: {
            color: doc.getPropertyValue('--p-text-muted-color'),
            // For a horizontal bar the X axis carries the values — show whole numbers.
            ...(cfg.horizontal
              ? { precision: 0, stepSize: 1, callback: (v: number | string) => this.format(+v) }
              : {}),
          },
          grid: { color: doc.getPropertyValue('--p-content-border-color') },
          ...(cfg.horizontal ? { beginAtZero: true } : {}),
        },
        y: {
          ticks: {
            color: doc.getPropertyValue('--p-text-muted-color'),
            // For a vertical bar or line the Y axis carries the values — show whole numbers.
            ...(cfg.horizontal
              ? {}
              : { precision: 0, stepSize: 1, callback: (v: number | string) => this.format(+v) }),
          },
          grid: { color: doc.getPropertyValue('--p-content-border-color') },
          ...(cfg.horizontal ? {} : { beginAtZero: true }),
        },
      },
    };
  });

  readonly chartData = computed(() => {
    const cfg = this.config();
    const chartType = cfg.type ?? 'line';
    const labels = cfg.data.map((item) => item.label);
    const values = cfg.data.map((item) => item.value);
    const doc = this.tokens();

    if (chartType === 'doughnut' || chartType === 'pie') {
      const colors = ['cyan', 'orange', 'purple', 'pink', 'green', 'blue', 'yellow', 'red'].map(
        (c) => doc.getPropertyValue(`--p-${c}-500`),
      );
      return {
        labels,
        datasets: [{ data: values, backgroundColor: colors }],
      };
    }

    const color = cfg.color ?? 'cyan';
    const borderColor = doc.getPropertyValue(`--p-${color}-500`);
    const backgroundColor = doc.getPropertyValue(`--p-${color}-100`);

    return {
      labels,
      datasets: [
        {
          data: values,
          fill: chartType === 'line',
          borderColor,
          backgroundColor: chartType === 'line' ? backgroundColor : borderColor,
          tension: chartType === 'line' ? 0.4 : undefined,
          barThickness: chartType === 'bar' && cfg.horizontal ? 20 : undefined,
        },
      ],
    };
  });

  readonly chartPlugins = [ChartDataLabels];
}
