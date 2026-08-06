import { formatNumber } from '@angular/common';
import {
  Component,
  computed,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  input,
  LOCALE_ID,
  viewChild,
} from '@angular/core';
import { ThemeManager } from '@core/theme';
import { PaletteColor } from '@shared/types';
import {
  ArcElement,
  BarController,
  BarElement,
  CategoryScale,
  Chart,
  ChartData,
  ChartOptions,
  ChartType,
  DoughnutController,
  Filler,
  Legend,
  LinearScale,
  LineController,
  LineElement,
  PieController,
  PointElement,
  Tooltip,
} from 'chart.js';
import ChartDataLabels from 'chartjs-plugin-datalabels';
import { Card } from 'primeng/card';

/**
 * Only what this card actually draws, rather than `registerables` — tree-shaking keeps the rest of
 * Chart.js out of the bundle. Registration is global and idempotent, so module scope is the right
 * place for it.
 */
Chart.register(
  LineController,
  BarController,
  DoughnutController,
  PieController,
  LineElement,
  PointElement,
  BarElement,
  ArcElement,
  CategoryScale,
  LinearScale,
  Filler,
  Tooltip,
  Legend,
);

/** Segment colours for doughnut/pie, cycled in order. Built-in palette names, resolved at runtime. */
const SLICE_PALETTE: PaletteColor[] = [
  'cyan',
  'orange',
  'purple',
  'pink',
  'green',
  'blue',
  'yellow',
  'red',
];

export interface ChartDataPoint {
  label: string;
  value: number;
}

export interface ChartCardConfig {
  title: string;
  subtitle: string;
  data: ChartDataPoint[];
  color?: PaletteColor;
  type?: 'line' | 'bar' | 'doughnut' | 'pie';
  horizontal?: boolean;
  /**
   * Localized unit appended to tooltip values (e.g. "adet", "pcs", "gr").
   * The caller supplies it because a chart cannot know what it is counting.
   */
  valueSuffix?: string;
}

/**
 * Reusable chart card.
 *
 * Drives Chart.js directly rather than through `p-chart`, which PrimeNG deprecated in v22 (its
 * replacement, PrimeUI PRO Charts, has no Angular build yet). This card already produced every
 * dataset and option, so owning the canvas costs a few lines and removes the deprecation.
 */
@Component({
  selector: 'app-chart-card',
  imports: [Card],
  templateUrl: './chart-card.html',
})
export class ChartCard {
  readonly config = input.required<ChartCardConfig>();

  private readonly canvas = viewChild.required<ElementRef<HTMLCanvasElement>>('canvas');
  private readonly locale = inject(LOCALE_ID);
  private readonly theme = inject(ThemeManager);
  private chart?: Chart;

  constructor() {
    effect(() => {
      const type = this.type();
      const data = this.chartData();
      const options = this.chartOptions();

      // Rebuild rather than patch: switching type or axis orientation invalidates scales, and these
      // datasets are small enough that a fresh instance is cheaper than reconciling one.
      this.chart?.destroy();
      this.chart = new Chart(this.canvas().nativeElement, {
        type,
        data,
        options,
        plugins: [ChartDataLabels],
      });
    });

    inject(DestroyRef).onDestroy(() => this.chart?.destroy());
  }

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

  /** The effective chart type — `type` is optional on the config and defaults to a line. */
  private readonly type = computed<ChartType>(() => this.config().type ?? 'line');

  private readonly isRound = computed(() => this.type() === 'doughnut' || this.type() === 'pie');

  private readonly chartOptions = computed<ChartOptions>(() => {
    const cfg = this.config();
    const isRound = this.isRound();
    const doc = this.tokens();

    // On a round chart the label sits on the slice, so it takes the slice's own darkest stop —
    // same ramp, guaranteed contrast. A flat white failed on the lighter slices (yellow, orange).
    // Only round charts show these labels, so a line/bar card skips eight style reads per rebuild —
    // and gets no `color` callback either, because indexing into the empty array would be `% 0`.
    let sliceLabels: ChartOptions['plugins'] = { datalabels: { display: false } };
    if (isRound) {
      const stops = SLICE_PALETTE.map((c) => doc.getPropertyValue(`--p-${c}-950`));
      sliceLabels = {
        datalabels: {
          display: true,
          color: (ctx) => stops[ctx.dataIndex % stops.length],
          font: { weight: 'bold', size: 14 },
          formatter: (value: number) => (value > 0 ? this.format(value) : ''),
        },
      };
    }

    const base: ChartOptions = {
      maintainAspectRatio: false,
      plugins: {
        legend: {
          display: isRound,
          position: 'bottom',
          labels: {
            color: doc.getPropertyValue('--p-text-color'),
            usePointStyle: true,
            padding: 15,
          },
        },
        tooltip: {
          callbacks: {
            label: (context) => {
              const raw = context.parsed as number | { x: number; y: number };
              let value: number;
              if (typeof raw === 'number') value = raw;
              else value = raw?.[cfg.horizontal ? 'x' : 'y'] ?? 0;

              const suffix = cfg.valueSuffix ? ` ${cfg.valueSuffix}` : '';
              return isRound
                ? `${context.label || ''}: ${this.format(value)}${suffix}`
                : `${this.format(value)}${suffix}`;
            },
          },
        },
        ...sliceLabels,
      },
    };

    if (isRound) return base;

    // Whichever axis carries the values shows whole numbers; the other one carries the labels.
    const valueAxis = {
      ticks: {
        color: doc.getPropertyValue('--p-text-muted-color'),
        precision: 0,
        stepSize: 1,
        callback: (v: number | string) => this.format(+v),
      },
      grid: { color: doc.getPropertyValue('--p-content-border-color') },
      beginAtZero: true,
    };
    const labelAxis = {
      ticks: { color: doc.getPropertyValue('--p-text-muted-color') },
      grid: { color: doc.getPropertyValue('--p-content-border-color') },
    };

    return {
      ...base,
      indexAxis: cfg.horizontal ? 'y' : 'x',
      scales: cfg.horizontal ? { x: valueAxis, y: labelAxis } : { x: labelAxis, y: valueAxis },
    };
  });

  private readonly chartData = computed<ChartData>(() => {
    const cfg = this.config();
    const type = this.type();
    const doc = this.tokens();
    const labels = cfg.data.map((item) => item.label);
    const values = cfg.data.map((item) => item.value);

    if (this.isRound()) {
      return {
        labels,
        datasets: [
          {
            data: values,
            backgroundColor: SLICE_PALETTE.map((c) => doc.getPropertyValue(`--p-${c}-500`)),
          },
        ],
      };
    }

    const color = cfg.color ?? 'cyan';
    const line = doc.getPropertyValue(`--p-${color}-500`);
    const fill = doc.getPropertyValue(`--p-${color}-100`);

    return {
      labels,
      datasets: [
        {
          data: values,
          fill: type === 'line',
          borderColor: line,
          backgroundColor: type === 'line' ? fill : line,
          tension: type === 'line' ? 0.4 : undefined,
          barThickness: type === 'bar' && cfg.horizontal ? 20 : undefined,
        },
      ],
    };
  });
}
