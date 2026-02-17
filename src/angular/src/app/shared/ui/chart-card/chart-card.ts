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

/**
 * Reusable chart card component
 * Supports line, bar, doughnut, and pie charts with optional horizontal orientation
 * Uses PrimeNG CSS custom properties for consistent theming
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
    const doc = getComputedStyle(document.documentElement);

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
          ticks: {
            color: doc.getPropertyValue('--p-text-muted-color'),
            // Horizontal bar'da X ekseni değer ekseni, tam sayı göster
            ...(cfg.horizontal ? { precision: 0, stepSize: 1 } : {}),
          },
          grid: { color: doc.getPropertyValue('--p-content-border-color') },
          ...(cfg.horizontal ? { beginAtZero: true } : {}),
        },
        y: {
          ticks: {
            color: doc.getPropertyValue('--p-text-muted-color'),
            // Normal bar veya line'da Y ekseni değer ekseni, tam sayı göster
            ...(cfg.horizontal ? {} : { precision: 0, stepSize: 1 }),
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
    const doc = getComputedStyle(document.documentElement);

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
