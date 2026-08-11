import { formatNumber } from '@angular/common';
import {
  afterRenderEffect,
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  input,
  LOCALE_ID,
  viewChild,
} from '@angular/core';
import { ThemeManager } from '@core/theme';
// Type-only, so it is erased at build and pulls nothing into this module's graph — see below.
import type { ApexChart, ApexOptions, default as ApexCharts } from 'apexcharts';
import { Card } from 'primeng/card';
import { CardHeader } from '../card-header/card-header';

let apexCharts: Promise<typeof ApexCharts> | undefined;
let zoomExtras: Promise<unknown> | undefined;

/**
 * Loads ApexCharts on first render and caches the promise, so the second card awaits the same one.
 *
 * **`import()`, not a static import, and that is the whole point.** A static import would put the
 * library in this module's graph, the barrel re-exports this component, and `app.ts` — the eager
 * root — imports that barrel: the 573 kB would then be fetched and evaluated before `main` runs, on
 * every cold load including login, landing and the public QR page. Measured on the built output:
 * `main` had two static imports pulling 2.14 MB raw, with `apexcharts-canvas` in one of them. A
 * dynamic import is an unconditional split point in esbuild, so the library now leaves that graph
 * whatever else imports the barrel — which is why the fix lives here and not in the barrel.
 *
 * Per-type entries rather than the full bundle: `/line` carries the core class, `/bar` and `/pie`
 * register their types onto it. Features are opt-in the same way and fail *silently* when missing —
 * a donut without `features/legend` draws its slices and no legend, with no error to say why.
 */
function loadApexCharts(): Promise<typeof ApexCharts> {
  apexCharts ??= Promise.all([
    import('apexcharts/line'),
    import('apexcharts/bar'),
    import('apexcharts/pie'),
    import('apexcharts/features/legend'),
  ])
    .then(([core]) => core.default)
    // Drop a failed load from the cache. Without this the *rejected* promise is what `??=` keeps
    // for the rest of the session, so one bad fetch — a stale hashed chunk after a redeploy while
    // the SPA is open, or an offline blip — would blank every chart on every page until reload.
    .catch((error: unknown) => {
      apexCharts = undefined;
      throw error;
    });
  return apexCharts;
}

/**
 * The zoom toolbar and the export buttons it hosts, loaded only for a `zoomable` config — see
 * {@link ZOOM}. Held out of {@link loadApexCharts} because they are 58 kB raw / 15 kB gzipped that
 * exactly one chart in the app asks for: inside that `Promise.all`, no chart anywhere — the four
 * donuts and bars on this dashboard, every card on the platform dashboard — could draw its first
 * pixel until a toolbar none of them show had been fetched and parsed.
 *
 * Loading `features/toolbar` turns the library's own defaults back on (`toolbar.show` and
 * `zoom.enabled` are both true out of the box), so the base options below switch them off again and
 * only `zoomable` configs opt back in.
 */
function loadZoomExtras(): Promise<unknown> {
  zoomExtras ??= Promise.all([
    import('apexcharts/features/toolbar'),
    import('apexcharts/features/exports'),
    // Dropped from the cache on failure, same reason as above.
  ]).catch((error: unknown) => {
    zoomExtras = undefined;
    throw error;
  });
  return zoomExtras;
}

/** One point of a single-series chart — its own label and its own value. */
export interface ChartDataPoint {
  label: string;
  value: number;
}

/** One line, or one segment of every column, positionally aligned with `categories`. */
export interface ChartSeries {
  name: string;
  data: number[];
}

/** Label-and-value pairs: the shape every chart in the app used before month × dimension arrived. */
export interface SingleSeriesConfig {
  title: string;
  /** Defaults to `line`. */
  type?: 'line' | 'bar' | 'donut';
  data: ChartDataPoint[];
}

/**
 * Several series over one shared x axis — this year against last year, or a month split by category.
 *
 * `donut` is missing from this union deliberately: it draws one flat array of values, so a second
 * series would be dropped without an error.
 */
export interface MultiSeriesConfig {
  title: string;
  /** Defaults to `line`. */
  type?: 'line' | 'bar';
  series: ChartSeries[];
  /** The x axis. Every series' `data` must be this long. */
  categories: string[];
  /**
   * Indices of the series to print each value beside, mapped onto ApexCharts' `enabledOnSeries`.
   *
   * Omitted means "only when there is a single series" — the one case where labels cannot collide.
   * Name the series you want rather than switching them all on: two labelled lines print two numbers
   * per x position, and wherever the lines cross they land on top of each other.
   */
  labelSeries?: number[];
  /**
   * Grows the plot past the card's default `h-64 sm:h-80` — see {@link ChartCard.plotHeightClass}.
   * For a chart with enough series that the default height crowds the legend against the lines.
   */
  tall?: boolean;
  /**
   * Adds the zoom toolbar and drag-to-zoom to this chart. Off everywhere else, deliberately: a
   * toolbar on every card is chrome earning nothing on a donut or a two-line trend, and on a twelve-
   * category axis with room to spare there is nothing to zoom into that is not already on screen.
   */
  zoomable?: boolean;
}

export type ChartCardConfig = SingleSeriesConfig | MultiSeriesConfig;

/**
 * Seven categorical hues, assigned by position and never cycled — one array per surface, because
 * light and dark each need their own contrast-checked values, not one hex reused across both.
 *
 * Seven Tailwind v4 families — blue, orange, cyan, yellow, pink, green, violet — from the app's own
 * OKLCH palette, not invented hex, chosen and validated (`validate_palette.js`) against this app's
 * actual chart surfaces so no two read as the same color. The closest remaining pairs lean on the
 * ranking table under every chart on this dashboard, not on hue alone, to stay disambiguated.
 *
 * ApexCharts ships five and wraps: a sixth series repeats hue one, a seventh repeats hue two —
 * measured on the month × dimension chart, where two lines came out the same blue and two the same
 * green. A stacked column hides that (position tells them apart); a line chart does not.
 */
const CATEGORICAL_LIGHT = ['#1447e6', '#ca3500', '#0092b8', '#d08700', '#fb64b6', '#008236', '#7008e7'];
const CATEGORICAL_DARK = ['#2b7fff', '#ca3500', '#0092b8', '#d08700', '#f6339a', '#00a63e', '#8e51ff'];

/**
 * What `zoomable` turns on. Two of these settings override a library default, and each override is
 * the difference between a usable control and a trap:
 *
 * - `autoScaleYaxis` ships **off**. Zoom into three quiet months on an axis scaled for the busy ones
 *   and the lines sit flat on the floor — the zoom "works" and shows nothing.
 * - `allowMouseWheelZoom` ships **on**. On a page that scrolls, a wheel over the chart would zoom it
 *   instead of scrolling past it, and the reader never asked for that.
 *
 * `download` stays on: `features/exports` is loaded, so the button does what it says — PNG, SVG or
 * CSV of exactly what's on screen. `selection` stays off; it arms range-*selection*, which only
 * means something to a chart wired into a linked view, and nothing here listens for it.
 */
const ZOOM: NonNullable<ApexOptions['chart']> = {
  zoom: { enabled: true, type: 'x', autoScaleYaxis: true, allowMouseWheelZoom: false },
  toolbar: {
    show: true,
    autoSelected: 'zoom',
    tools: {
      download: true,
      selection: false,
      zoom: true,
      zoomin: true,
      zoomout: true,
      pan: true,
      reset: true,
    },
  },
};

/**
 * Reusable chart card.
 *
 * Drives ApexCharts directly rather than through `ng-apexcharts`, whose API is one `@Input` per
 * option group — twenty bindings to spread a single computed object back across. The only thing the
 * wrapper really buys is destroying the chart on teardown, which is one line here.
 *
 * **Almost nothing about how the chart looks is set here** — no fonts, no label placement;
 * ApexCharts' own defaults draw all of it. What is set is correctness rather than taste:
 * `theme.mode`, which picks between the two schemes the library already ships (without it the axis
 * text stays near-black and vanishes on the dark surface); the number formatters, which are locale
 * correctness (see `format`); and — on multi-series charts only — {@link CATEGORICAL_LIGHT} /
 * {@link CATEGORICAL_DARK} plus a 3px stroke, because the default palette cycles past five series.
 * Single-series and donut charts keep the library's defaults untouched, so nothing already on
 * screen elsewhere in the app shifts.
 */
@Component({
  selector: 'app-chart-card',
  imports: [Card, CardHeader],
  templateUrl: './chart-card.html',
})
export class ChartCard {
  readonly config = input.required<ChartCardConfig>();

  private readonly plot = viewChild.required<ElementRef<HTMLElement>>('plot');
  private readonly theme = inject(ThemeManager);
  private readonly locale = inject(LOCALE_ID);

  /**
   * Formats every number the chart prints, because ApexCharts' own output is locale-blind and these
   * cards sit on the same page as tables that are not. That gap is what `8ebb567e` closed for the
   * Chart.js version — a Turkish user saw `1.271,62` in a table and `1271.62` on the card above it —
   * and it reopens under any library that formats numbers itself.
   *
   * `chart.defaultLocale` does **not** close it: the bundled locale files carry month names, day
   * names and toolbar labels only, with no decimal or grouping separator anywhere in them. A
   * formatter is the only hook. `DecimalPipe` cannot reach these labels either — ApexCharts draws
   * them into its own SVG, outside Angular's template.
   */
  private readonly format = (value: number) => formatNumber(value, this.locale, '1.0-2');

  /**
   * The default `h-64 sm:h-80` crowds a legend of seven against the lines above it — measured on the
   * month × dimension chart, where the bottom two series sat under the legend row. `tall` swaps in
   * `h-80 sm:h-96` instead, giving the plot the extra room rather than shrinking the legend text or
   * reaching for a scroll/zoom interaction the chart's data does not otherwise call for.
   */
  protected readonly plotHeightClass = computed(() => {
    const cfg = this.config();
    return 'series' in cfg && cfg.tall ? 'h-80 sm:h-96' : 'h-64 sm:h-80';
  });

  /** Whether this card has to wait on {@link loadZoomExtras} before it can draw. */
  private readonly zoomable = computed(() => {
    const cfg = this.config();
    return 'series' in cfg && cfg.zoomable === true;
  });

  /** The live instance, kept across option changes rather than rebuilt — see the effect. */
  private chart: ApexCharts | undefined;

  /** What {@link chart} was constructed as. Only a change here forces a rebuild. */
  private renderedType: ApexChart['type'];

  /**
   * The tail of every draw so far. Each effect run chains onto it and teardown waits on it, which is
   * what serialises the whole thing: `destroy()` called mid-`render()` leaves the first SVG in the
   * host and the next draw puts a second one beside it.
   */
  private pending: Promise<unknown> = Promise.resolve();

  private disposed = false;

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.disposed = true;
      const chart = this.chart;
      this.chart = undefined;
      void this.pending.finally(() => chart?.destroy());
    });

    // `afterRenderEffect`, not `effect` — Angular's own answer for "integrate a 3rd-party library
    // that requires direct DOM access", and its documented example is literally a chart library.
    // The difference is not cosmetic: `effect` runs *before* Angular updates the DOM, and
    // ApexCharts sizes its SVG by measuring the host element once, at construction. Under `effect`
    // it measured 612px for a box that settles at 576px (the card body's 2 × 18px padding), so
    // every chart overhung its card by 18px until the next window resize.
    afterRenderEffect({
      // The phase is spelled out rather than left to the callback shorthand, which silently picks
      // this one. `render()` measures the element and draws into it in the same call, so the read
      // and the write cannot be split across the `read` / `write` phases the docs prefer.
      mixedReadWrite: () => {
        // Read every signal synchronously — this callback is the tracking context, so a read after
        // the await below would not register as a dependency and the chart would stop updating.
        const host = this.plot().nativeElement;
        const options = this.options();
        const zoomable = this.zoomable();
        const type = options.chart?.type;

        // Chained, not fired in parallel: a metric switch during the first render would otherwise
        // patch an instance that does not exist yet. The leading catch keeps one failed draw from
        // wedging every draw after it.
        this.pending = this.pending
          .catch(() => undefined)
          .then(async () => {
            const ApexCharts = await loadApexCharts();

            // One extra sequential import, paid by the single zoomable chart rather than by all the
            // others. Swallowed on failure: a chart without its toolbar beats no chart at all, and
            // an unregistered feature is exactly what ApexCharts ignores silently.
            if (zoomable) await loadZoomExtras().catch(() => undefined);

            // Teardown can win the race on a fast navigation away; without this the chart would be
            // built into a detached element and never destroyed.
            if (this.disposed) return;

            // Patch the live instance when only the numbers moved. This is the frequent path by far
            // — the metric and dimension selectors are the section's primary control, and each click
            // used to mean a full SVG teardown and rebuild of a seven-series chart. It is also what
            // the library intends: its own React and Vue wrappers call `updateOptions` on a prop
            // change rather than re-creating.
            //
            // `overwriteInitialConfig` so the zoom toolbar's reset button returns to the metric the
            // reader is looking at now, instead of the one the card first drew. Animation off: this
            // is a value swap in place, and replaying the entry animation on every click reads as a
            // flicker rather than as feedback.
            if (this.chart && this.renderedType === type) {
              await this.chart.updateOptions(options, true, false, false, true);
              return;
            }

            // Rebuild only when the type itself changed — `updateOptions` cannot morph across types
            // without the v6 cross-type feature, which is not in `loadApexCharts`'s import list.
            this.chart?.destroy();

            const chart = new ApexCharts(host, options);
            this.chart = chart;
            this.renderedType = type;
            await chart.render();
          })
          // The load failure is already surfaced by `loadApexCharts`; swallowing the echo here keeps
          // one bad chunk from raising an unhandled rejection per card.
          .catch(() => undefined);
      },
    });
  }

  private readonly options = computed<ApexOptions>(() => {
    const cfg = this.config();
    const type = cfg.type ?? 'line';

    // See the `grid` comment below — the same fixed `#e0e0e0` this recolours is also the default
    // for the x axis's own border line and tick marks, and reads just as bright in dark mode.
    // `#3f3f46` — the app's own `border-surface` tone — measured legible on a UI divider but nearly
    // invisible as a thin SVG stroke on the chart's dark surface; `#52525b` (one zinc step lighter)
    // is the value that actually reads at 1px.
    const gridColor = this.theme.isDark() ? '#52525b' : '#e2e8f0';

    const base: ApexOptions = {
      // `height` fills the template's sized box; everything else about how this draws — font, label
      // placement, legend — is left to ApexCharts' own defaults. Both off unless `zoomable` asks for
      // them below: the library ships `toolbar.show: true` and `zoom.enabled: true`, so without this
      // every card would have grown a toolbar the moment `features/toolbar` joined the import list.
      chart: { type, height: '100%', toolbar: { show: false }, zoom: { enabled: false } },
      theme: { mode: this.theme.isDark() ? 'dark' : 'light' },
      // Covers every branch: a donut's hover value runs through this formatter too, since the
      // non-axis path calls the same `yLbFormatter` with the point index as its series index.
      tooltip: { y: { formatter: this.format } },
      // `theme.mode: 'dark'` only recolours text (ApexCharts' `foreColor`) — grid lines stay at the
      // library's fixed `#e0e0e0` regardless of mode, which the `facet` feature would normally swap
      // via `--apx-*` tokens, but that feature isn't in `loadApexCharts`'s import list. In light mode
      // `#e0e0e0` reads fine — it happens to sit close to the app's own `border-surface` (`#e2e8f0`)
      // — but on the app's dark surface it comes out as a stark near-white line.
      grid: { borderColor: gridColor },
    };

    // The x axis's own border line and tick marks default to the same `#e0e0e0` as the grid, for
    // the same reason — spelled out once here since all three branches below set `xaxis`.
    const axisLine = { color: gridColor };

    // Several series over one x axis. Kept first because the other two branches both read `data`,
    // which this shape does not carry.
    if ('series' in cfg) {
      const labelled = cfg.labelSeries ?? (cfg.series.length === 1 ? [0] : []);

      return {
        ...base,
        chart: { ...base.chart, ...(cfg.zoomable ? ZOOM : {}) },
        colors: this.theme.isDark() ? CATEGORICAL_DARK : CATEGORICAL_LIGHT,
        // 3px: thin enough that seven crossing lines don't read as a solid ribbon, thick enough
        // to stay visible next to the 2px grid lines. 2px measured too close to the grid weight —
        // a crossing was hard to tell from the gridline under it.
        stroke: { width: 3 },
        series: cfg.series,
        xaxis: { categories: cfg.categories, axisBorder: axisLine, axisTicks: axisLine },
        yaxis: { labels: { formatter: this.format } },
        // Defaulting to none is legibility rather than taste: `bar` inherits ApexCharts' global
        // `enabled: true`, which on a twelve-month chart split seven ways prints eighty-four
        // numbers over marks too small to hold them.
        dataLabels: {
          enabled: labelled.length > 0,
          enabledOnSeries: labelled,
          // Zeros are dropped rather than drawn. A month with no sales already reads as a point on
          // the baseline, and its "0" would sit in the same few pixels as the x-axis label under it
          // — which is exactly the run of empty months a young tenant's chart opens with.
          formatter: (val) => (typeof val === 'number' && val !== 0 ? this.format(val) : ''),
        },
      };
    }

    // A donut takes flat values plus a parallel `labels` array; an axis chart takes named series
    // with its labels on the x axis. Passing either shape to the other renders nothing.
    return type === 'donut'
      ? {
          ...base,
          series: cfg.data.map((d) => d.value),
          labels: cfg.data.map((d) => d.label),
          // A slice label is a percentage, which ApexCharts writes as `val.toFixed(1) + '%'`. Its
          // one decimal is worth keeping; its hardcoded dot is the thing being fixed.
          dataLabels: {
            formatter: (val) =>
              typeof val === 'number' ? `${formatNumber(val, this.locale, '1.1-1')}%` : '',
          },
        }
      : {
          ...base,
          series: [{ name: cfg.title, data: cfg.data.map((d) => d.value) }],
          xaxis: {
            categories: cfg.data.map((d) => d.label),
            axisBorder: axisLine,
            axisTicks: axisLine,
          },
          yaxis: { labels: { formatter: this.format } },
          // `bar` prints the raw value on every column — it inherits the global `enabled: true`,
          // unlike `line`, whose own defaults switch data labels off and ignore this.
          dataLabels: { formatter: (val) => (typeof val === 'number' ? this.format(val) : '') },
        };
  });
}
