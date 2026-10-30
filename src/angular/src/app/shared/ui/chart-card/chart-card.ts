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
import { injectT } from '@core/i18n';
import { ThemeManager } from '@core/theme';
import { BREAKPOINT, mediaQuerySignal } from '@core/utils/media-query.signal';
// Type-only, so it is erased at build and pulls nothing into this module's graph — see below.
import type { ApexChart, ApexOptions, default as ApexCharts } from 'apexcharts';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { Popover } from 'primeng/popover';
import { CardHeader } from '../card-header/card-header';

let apexCharts: Promise<typeof ApexCharts> | undefined;
let zoomExtras: Promise<unknown> | undefined;
let heatmapType: Promise<unknown> | undefined;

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
 *
 * **`area` needs no entry of its own.** `apexcharts/area` and `apexcharts/line` resolve to the same
 * 67 582-byte module — verified byte-identical in `node_modules` — because one bundle registers the
 * whole cartesian family (line, area, scatter, bubble, rangeArea). Adding the alias to this list
 * would fetch the same chunk under a second name.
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

/**
 * The heatmap type, loaded only for a config that asks for one — 14.9 kB raw beside the core, and
 * exactly one card in the app draws it.
 *
 * Held out of {@link loadApexCharts} for the reason its own comment gives: inside that `Promise.all`
 * no chart anywhere could draw its first pixel until a type none of them use had been fetched and
 * parsed. Registration is a side effect of the import, so nothing is read off the module.
 */
function loadHeatmap(): Promise<unknown> {
  heatmapType ??= import('apexcharts/heatmap').catch((error: unknown) => {
    // Dropped from the cache on failure, same reason as above.
    heatmapType = undefined;
    throw error;
  });
  return heatmapType;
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
  /**
   * Marks this series as the benchmark rather than the subject — last year beside this year.
   *
   * On an `area` chart it is drawn as a dashed line with no fill, so the one filled shape on the
   * card is the one the reader is being asked to look at. Two translucent areas over each other
   * read as a third colour wherever they overlap, and neither outline survives it.
   *
   * On a `bar` chart it is drawn in a muted neutral instead of a palette hue — see
   * {@link BENCHMARK_LIGHT} — so last week stands behind this week rather than beside it as an
   * equal. Ignored on `line`, where every series is already drawn the same way.
   */
  comparison?: boolean;
}

/** Label-and-value pairs: the shape every chart in the app used before month × dimension arrived. */
export interface SingleSeriesConfig {
  title: string;
  /** Defaults to `line`. */
  type?: 'line' | 'bar' | 'donut';
  data: ChartDataPoint[];
  /**
   * Lays a `bar` chart's bars sideways, their names down the left — for a ranking of named things (provinces,
   * product groups) whose names would not fit, or would turn on their side, under upright columns on a phone.
   * The value axis is then the bottom one, so the number formatting moves there with it.
   */
  horizontal?: boolean;
}

/**
 * Several series over one shared x axis — this year against last year, or a month split by category.
 *
 * `donut` is missing from this union deliberately: it draws one flat array of values, so a second
 * series would be dropped without an error.
 */
export interface MultiSeriesConfig {
  title: string;
  /**
   * Defaults to `line`. `area` is a line with the ground under it filled — for a quantity where the
   * volume is part of the reading, not just the direction. See {@link ChartSeries.comparison} for
   * how a second series is drawn on one.
   */
  type?: 'line' | 'bar' | 'area';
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
   * Shrinks the plot below the default wherever the page is a single column — see
   * {@link ChartCard.plotHeightClass}. For a chart that sits under a headline figure and only has to
   * show the shape of a handful of buckets: the figure is the reading, and the chart must not push
   * it off a phone's first screen.
   */
  compact?: boolean;
  /**
   * Adds the zoom toolbar and drag-to-zoom to this chart. Off everywhere else, deliberately: a
   * toolbar on every card is chrome earning nothing on a donut or a two-line trend, and on a twelve-
   * category axis with room to spare there is nothing to zoom into that is not already on screen.
   */
  zoomable?: boolean;
}

/** One cell of a heatmap: its column, and the value its colour encodes. */
export interface HeatmapPoint {
  /** The column this cell sits in. Must be unique within a row and identical across rows. */
  x: string;
  y: number;
  /**
   * What this single cell is, spelled out for its tooltip — "5 Ağustos 2026, Çarşamba".
   *
   * Needed because {@link x} names the *column*, not the cell: on a calendar every column is a whole
   * week, so the tooltip could otherwise only say which weekday row was hovered ("Pt: 433,05") and
   * the reader had 52 candidate Mondays. The row and column together identify the day, and only the
   * caller can turn that back into a date in the reader's language.
   */
  label?: string;
}

/**
 * A grid of coloured cells — one row per series, one column per `x`.
 *
 * Unlike the two shapes above, this one names its `type` rather than defaulting: `series` alone
 * cannot tell it apart from {@link MultiSeriesConfig}, whose `data` is a flat array of numbers.
 */
export interface HeatmapConfig {
  title: string;
  type: 'heatmap';
  /** Rows, drawn bottom-to-top — ApexCharts stacks the first series at the bottom. */
  series: { name: string; data: HeatmapPoint[] }[];
  /** @see MultiSeriesConfig.tall */
  tall?: boolean;
  /**
   * Rewrites each column's axis label, given its `x`. Return an empty string to leave a column
   * unlabelled — how a year-long calendar prints one month name per month rather than 53 dates.
   */
  xLabel?: (x: string) => string;
  /**
   * The unit printed after each cell's value in its tooltip — "gr", "adet". Optional, but a grid of
   * colours has nowhere else to say what it is measuring.
   */
  unit?: string;
  /**
   * One sentence saying what a cell is and what its colour means, shown behind the header's `?`.
   *
   * Split this way because neither side knows the whole answer: the caller knows a cell is a day of
   * trading, this component knows where the colour boundaries fell. The legend under the sentence is
   * built from the real bands, so the reader is told the actual numbers rather than "darker is more".
   */
  help?: string;
  /** What an unsold cell is called in the legend — "Satış yok". The caller's words, for its domain. */
  emptyLabel?: string;
  /**
   * The narrowest a single column may be drawn, in pixels. Where the card cannot give every column
   * that much, the plot keeps this width and scrolls sideways inside the card instead of shrinking.
   *
   * **For a grid that is read cell by cell, and only for one.** A trend line still says something at
   * 25px a month — the shape is the reading — but a year of trading as 53 columns on a phone is
   * 5.8px a week, which is not a small calendar but a smear. Every other chart on the dashboard fits
   * and stays fitting; this is the shape that cannot, which is why GitHub's contribution graph — the
   * same 53 × 7 grid — swipes on a phone rather than shrinking too.
   */
  minPointWidth?: number;
}

export type ChartCardConfig = SingleSeriesConfig | MultiSeriesConfig | HeatmapConfig;

const isHeatmap = (config: ChartCardConfig): config is HeatmapConfig => config.type === 'heatmap';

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
const CATEGORICAL_LIGHT = [
  '#1447e6',
  '#ca3500',
  '#0092b8',
  '#d08700',
  '#fb64b6',
  '#008236',
  '#7008e7',
];
const CATEGORICAL_DARK = [
  '#2b7fff',
  '#ca3500',
  '#0092b8',
  '#d08700',
  '#f6339a',
  '#00a63e',
  '#8e51ff',
];

/**
 * What a {@link ChartSeries.comparison} bar is filled with: a neutral a step off the card's own
 * ground, per surface.
 *
 * A benchmark given a palette hue is read as a second subject — "geçen hafta" in orange beside "bu
 * hafta" in blue is two things competing. In the tone of the page's own dividers it reads as the
 * outline the coloured bar is measured against. Slate-300 on the light card and zinc-500 on the dark
 * one: each clear of its ground, and each well short of the first palette hue.
 */
const BENCHMARK_LIGHT = '#cbd5e1';
const BENCHMARK_DARK = '#71717a';

/**
 * The heatmap ramp: an empty cell, then four steps of the trend chart's blue.
 *
 * **Four discrete steps rather than the library's own continuous shading, and that is the whole
 * point of having them.** `enableShades` maps a value onto `1 - value/max` and applies it toward
 * black, which on this data — one 5.000 gr record day against a year of days under 200 — puts every
 * ordinary trading day within a few percent of black. "Sold nothing" and "sold a bracelet" then look
 * identical, which is the one distinction a sales calendar has to make.
 *
 * Blue rather than the brand's amber because a sequential ramp spans a wide lightness range and a
 * dark yellow *is* brown: amber-900 is the darkest step any amber ramp can take. Blue keeps its
 * identity across the whole range, and it is the hue the trend chart above already draws for the
 * same figure.
 *
 * Index 0 is "nothing sold" and is deliberately a neutral in the card's own tone rather than the
 * palest blue: an empty day is an absence, not the bottom of the scale.
 *
 * **The steps are spaced by measured perceptual distance, not by palette index.** The light ramp
 * opened on `blue-100`, which is ΔE2000 7.3 from the empty grey beside it — and at a 12px cell that
 * is not a distinction, it is a smudge: a June of light trading read as a June of no trading, which
 * is the same failure `enableShades` was rejected for. Starting on `blue-200` and re-spacing the
 * rest puts every gap in 13.2–21.4, with the empty→first step at 13.2. The dark ramp's tightest gap
 * is 10.9 and its empty→first is 23.8, so it was already clear of the floor and is left alone.
 *
 * Four bands, not five: a fifth stop halves the tightest gap (7.1 dark / 6.3 light, measured), and
 * a 12px cell is already small-field colour discrimination. Four plus empty is also what GitHub's
 * contribution graph settled on for the same grid.
 */
const HEATMAP_LIGHT = ['#f1f5f9', '#bfdbfe', '#60a5fa', '#2563eb', '#1e3a8a'];
const HEATMAP_DARK = ['#27272a', '#1e3a8a', '#2563eb', '#3b82f6', '#93c5fd'];

/**
 * Equal bands between zero and the busiest cell, one per stop after the first, plus a band for zero.
 *
 * The band count is the ramp's length, so changing how finely the calendar reads is adding or
 * removing a colour above and nothing else.
 *
 * Linear on the maximum rather than on quantiles: quantiles would guarantee every band is populated,
 * which is exactly the lie a calendar must not tell — a tenant with one extraordinary day should see
 * one dark cell and a field of pale ones, not a redistributed picture where its quietest quarter
 * looks busy. What the bands do fix is the *floor*: the palest band is a visible blue, so a day with
 * one sale is never mistaken for a day with none.
 */
function heatmapRanges(series: HeatmapConfig['series'], stops: string[]) {
  const max = Math.max(0, ...series.flatMap((row) => row.data.map((point) => point.y)));
  const bands = stops.length - 1;
  const step = max / bands;

  // Nothing sold in this metric all year — a real state, not an empty chart: a tenant that stocks
  // silver but has only ever sold gold keeps 'silver' in the metric selector, and every cell is
  // then zero. Dividing by that max makes every band `0 – 0`, which ApexCharts draws as one
  // inverted range (`from: 0.0001, to: 0`) and the legend prints four times over — four bands
  // carrying the identical label, which is also four duplicate `track` keys. One band is the whole
  // truth here.
  if (max === 0) return [{ from: 0, to: 0, color: stops[0] }];

  return [
    { from: 0, to: 0, color: stops[0] },
    // 0.0001 rather than 0: the smallest real value here is a single piece, or a hundredth of a
    // gram. Starting at 0 would put every empty cell in the first blue band instead.
    ...stops.slice(1).map((color, index) => ({
      from: index === 0 ? 0.0001 : step * index,
      to: index === bands - 1 ? Math.max(max, 0.0001) : step * (index + 1),
      color,
    })),
  ];
}

/**
 * Above this many x positions on a narrow screen, the axis prints a subset of its labels instead of
 * all of them.
 *
 * Measured rather than picked: a card on a 390px phone gives its plot 307px, and the labels that
 * collide there are the rhythm chart's 24 hours (12.8px each for "00:00") and the flow chart's 26
 * weeks. Twelve months at 25.6px still read, rotated — which is why the line sits above twelve and
 * not below it.
 */
const DENSE_TICKS = 14;

/**
 * Above this many points on a narrow screen, a line or area chart stops printing its values.
 *
 * Lower than {@link DENSE_TICKS} because a floating value label is far wider than an axis tick —
 * "5.005,88" is around 55px against 307px of plot — and unlike a bar's label it is anchored to
 * nothing, so ApexCharts' own overflow handling (which does hide a bar label that will not fit)
 * never gets a chance. Left unchecked they stacked three deep over the last three months.
 */
const DENSE_LABELS = 6;

/** `&`, `<` and `>` only — enough for text going into the one `innerHTML` this component writes. */
function escapeHtml(text: string): string {
  return text.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
}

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
  // A component host has no display of its own, and a vertical margin on an inline box is dropped.
  // Inside a `grid gap-6` — how the inventory and platform dashboards lay these out — the parent
  // blockifies the child and everything looks right, which is exactly why this went unnoticed: on
  // the sales panel the cards are children of a `space-y-4` instead, and every chart there sat flush
  // against the next with its 16px computed and silently ignored.
  host: { class: 'block' },
  imports: [Card, CardHeader, ButtonDirective, Popover],
  templateUrl: './chart-card.html',
})
export class ChartCard {
  readonly config = input.required<ChartCardConfig>();

  private readonly plot = viewChild.required<ElementRef<HTMLElement>>('plot');
  private readonly scroller = viewChild.required<ElementRef<HTMLElement>>('scroller');
  private readonly theme = inject(ThemeManager);
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  /**
   * Whether the card is on a phone-width screen, where the axis thins and floating value labels are
   * dropped — see {@link DENSE_TICKS} and {@link DENSE_LABELS}.
   *
   * The viewport, not the card: these cards go full-width on a narrow screen, so the two agree
   * wherever it matters. A chart squeezed into a narrow column of a wide window is the case this
   * misses, and there is none on the dashboard — every grid holding charts is one column by `lg`.
   */
  private readonly narrow = mediaQuerySignal(BREAKPOINT.belowSm);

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
   *
   * `compact` goes the other way, to `h-40 sm:h-48`, for the chart that rides under a headline
   * figure — see {@link MultiSeriesConfig.compact}. It opens back up at `xl`, where the card sits
   * beside a column of lists rather than above them: held at 192px there, it ended 160px short of
   * its neighbours and left a card-shaped hole under itself.
   */
  protected readonly plotHeightClass = computed(() => {
    const cfg = this.config();

    if (!('series' in cfg)) return 'h-64 sm:h-80';
    if (!isHeatmap(cfg) && cfg.compact) return 'h-40 sm:h-48 xl:h-72';

    return cfg.tall ? 'h-80 sm:h-96' : 'h-64 sm:h-80';
  });

  /**
   * The width the plot insists on, or undefined where it is happy to fit — see
   * {@link HeatmapConfig.minPointWidth}.
   *
   * Not a breakpoint and deliberately not one: it is a floor on how small a column may be drawn, so
   * it engages wherever the card is too narrow — a phone, a tablet in portrait, a desktop with the
   * sidebar expanded — and disengages the moment there is room. Nothing about it says "mobile".
   */
  protected readonly minPlotWidth = computed(() => {
    const cfg = this.config();

    if (!isHeatmap(cfg) || !cfg.minPointWidth) return undefined;

    return (cfg.series[0]?.data.length ?? 0) * cfg.minPointWidth;
  });

  /**
   * The scroll box's classes — empty for a chart that fits, which is most of them.
   *
   * `pb-3` is not spacing, it is headroom for the horizontal scrollbar. Turning on `overflow-x`
   * turns `overflow-y` on with it (CSS computes `visible` to `auto` when the other axis is not
   * visible), and the scrollbar then eats 11–15px off the bottom of a box whose height is exactly
   * its content's — so the box overflowed vertically by the width of its own scrollbar and grew a
   * second, vertical one to scroll those 15px. Twelve pixels of padding clears a thin scrollbar
   * with room to spare, and nothing is ever clipped because `overflow-y` never engages.
   */
  protected readonly scrollerClass = computed(() =>
    this.minPlotWidth() ? 'overflow-x-auto [scrollbar-width:thin] pb-3' : '',
  );

  /** The last height {@link fitSquareCells} wrote, so a re-measure that agrees redraws nothing. */
  private squaredHeight = '';

  /**
   * Whether the scroller has been parked at its right edge yet — done once, on the first draw that
   * overflows.
   *
   * A calendar's right edge is this week, which is the end a reader opens it for; left at the
   * default the card would open on a year ago. Once only, because after that the scroll position is
   * the reader's: switching the metric redraws the same 53 columns and yanking them back to the end
   * would undo a deliberate swipe.
   */
  private parkedAtEnd = false;

  /**
   * Heatmap only: give the plot box the height that makes its cells square.
   *
   * A heatmap cell is the grid divided by the row and column counts, so on a fixed-height box a
   * 53 × 7 calendar drew 20px × 36px dominoes standing on end, where the shape being read is
   * supposed to be a day. The height has to follow the width.
   *
   * **Both numbers in the formula are measured, not assumed.** How much of the box ApexCharts keeps
   * for its own axis labels moves with the card width, the locale's weekday abbreviations and the
   * font, so the constants this replaces — tuned once against one screen — came out ~8px per row
   * wrong on a wider one, which is a third of a cell. Letting it draw once and measuring what is
   * left over costs one extra pass and is right everywhere.
   *
   * The result is written as `cqw` rather than pixels so it stays right through a window resize or
   * the sidebar collapsing, with no observer: the reserve is a constant number of pixels, the width
   * it is subtracted from is live. Returns true when the box changed and the caller must redraw.
   */
  private fitSquareCells(host: HTMLElement, rows: number, columns: number): boolean {
    const grid = host.querySelector('.apexcharts-grid')?.getBoundingClientRect();

    if (!grid?.width || rows === 0 || columns === 0) return false;

    const reserveWidth = Math.round(host.clientWidth - grid.width);
    const reserveHeight = Math.round(host.clientHeight - grid.height);
    const height = `calc((100cqw - ${reserveWidth}px) * ${rows} / ${columns} + ${reserveHeight}px)`;

    // Compared against what was written, not against `style.height`: the browser normalises a
    // `calc()` on the way back out, so reading it would never match and every draw would redraw.
    if (this.squaredHeight === height) return false;

    this.squaredHeight = height;
    host.style.height = height;

    return true;
  }

  /** Whether this card has to wait on {@link loadZoomExtras} before it can draw. */
  private readonly zoomable = computed(() => {
    const cfg = this.config();
    return !isHeatmap(cfg) && 'series' in cfg && cfg.zoomable === true;
  });

  /** Whether this card has to wait on {@link loadHeatmap} before it can draw. */
  private readonly needsHeatmap = computed(() => isHeatmap(this.config()));

  /**
   * The heatmap's colour bands written out — a swatch and the range it covers — or null for every
   * other chart type, which is also what hides the header's `?`.
   *
   * Built from {@link heatmapRanges}, the same call that colours the cells, so the legend cannot
   * drift from the grid: change the ramp or the band count and this follows on the next draw. The
   * numbers are the point. "Darker is busier" is guessable; "375,95 – 501,27 gr" is the answer to
   * what the darkest square actually means, and it moves with the tenant, the metric and the year.
   */
  protected readonly legend = computed(() => {
    const cfg = this.config();

    if (!isHeatmap(cfg)) return null;

    const stops = this.theme.isDark() ? HEATMAP_DARK : HEATMAP_LIGHT;
    const unit = cfg.unit ? ` ${cfg.unit}` : '';

    return heatmapRanges(cfg.series, stops).map((band, index) => ({
      color: band.color,
      label:
        index === 0
          ? (cfg.emptyLabel ?? this.format(0))
          : `${this.format(band.from)} – ${this.format(band.to)}${unit}`,
    }));
  });

  protected readonly help = computed(() => {
    const cfg = this.config();

    return isHeatmap(cfg) ? cfg.help : undefined;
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
        const cfg = this.config();
        const zoomable = this.zoomable();
        const needsHeatmap = this.needsHeatmap();
        const type = options.chart?.type;
        const grid = isHeatmap(cfg)
          ? { rows: cfg.series.length, columns: cfg.series[0]?.data.length ?? 0 }
          : null;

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

            // Not swallowed, unlike the toolbar above. A missing feature is what ApexCharts ignores
            // silently — and an unregistered *type* draws an empty box with no error at all, which
            // is worse than the card staying blank and the failure reaching the outer catch.
            if (needsHeatmap) await loadHeatmap();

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
            } else {
              // Rebuild only when the type itself changed — `updateOptions` cannot morph across
              // types without the v6 cross-type feature, which is not in `loadApexCharts`'s imports.
              this.chart?.destroy();

              const chart = new ApexCharts(host, options);
              this.chart = chart;
              this.renderedType = type;
              await chart.render();
            }

            // After the draw, never before: what it measures is the space the draw left over. The
            // second draw is paid once — the height it settles on is a `calc()` off the live width,
            // so later redraws measure the same reserve and this returns false.
            if (grid && !this.disposed && this.fitSquareCells(host, grid.rows, grid.columns)) {
              await this.chart?.updateOptions({}, true, false);
            }

            this.parkAtEnd();
          })
          // The load failure is already surfaced by `loadApexCharts`; swallowing the echo here keeps
          // one bad chunk from raising an unhandled rejection per card.
          .catch(() => undefined);
      },
    });
  }

  /** @see parkedAtEnd */
  private parkAtEnd(): void {
    if (this.parkedAtEnd || this.disposed) return;

    const scroller = this.scroller().nativeElement;

    if (scroller.scrollWidth <= scroller.clientWidth) return;

    this.parkedAtEnd = true;
    scroller.scrollLeft = scroller.scrollWidth;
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

    /**
     * Seven labels instead of every one, on a narrow screen with more points than fit. `tickAmount`
     * counts intervals, so six of them prints seven evenly spaced labels — 43px apart on a phone's
     * 307px plot, where all 24 hours had been 12.8px apart and printed on top of each other.
     */
    const thinTicks = (points: number) =>
      this.narrow() && points > DENSE_TICKS ? { tickAmount: 6 } : {};

    // Kept ahead of the `'series' in cfg` test below, which this shape would otherwise satisfy — its
    // rows carry `{x, y}` points where a multi-series chart carries flat numbers, and the wrong
    // branch draws nothing rather than failing.
    if (isHeatmap(cfg)) {
      return {
        ...base,
        series: cfg.series,
        // Two lines — the day above, its figure below — which the default one-line
        // "row name: value" cannot express, since the row here is a weekday and the cell is a date.
        //
        // The date is read out of `cfg`, the object this method was handed, and not out of the
        // `w.config` copy ApexCharts passes back: `label` is a key the library knows nothing about
        // and nothing promises it survives the round trip through its own parser. Only the two
        // indices come from the library, and those are the one thing it is authoritative about.
        //
        // Built with ApexCharts' own class names so the box keeps its themed background and divider
        // rather than needing a second set of styles that would then drift from the other charts'.
        tooltip: {
          ...base.tooltip,
          custom: ({ seriesIndex, dataPointIndex }) => {
            const cell = cfg.series[seriesIndex]?.data[dataPointIndex];
            const value = this.format(cell?.y ?? 0) + (cfg.unit ? ` ${cfg.unit}` : '');
            const title = cell?.label ?? cfg.series[seriesIndex]?.name ?? '';

            return `<div class="apexcharts-tooltip-title">${escapeHtml(title)}</div>
              <div class="apexcharts-tooltip-series-group apexcharts-active" style="display:block">
                <div class="apexcharts-tooltip-text">
                  <div class="apexcharts-tooltip-y-group">
                    <span class="apexcharts-tooltip-text-y-value">${escapeHtml(value)}</span>
                  </div>
                </div>
              </div>`;
          },
        },
        // 365 numbers over cells a few pixels wide. The colour is the value here; the tooltip
        // reports the exact figure on hover.
        dataLabels: { enabled: false },
        // A hairline in the grid's own tone, so cells read as a grid of days rather than as bands of
        // colour running together across a week.
        stroke: { width: 1, colors: [gridColor] },
        plotOptions: {
          heatmap: {
            radius: 2,
            // The library's automatic shading, off. It was tried and it fails twice on this data:
            // left to its own defaults it takes a *different* palette hue per series — which is
            // right when the rows are unrelated categories and wrong here, where they are weekdays,
            // so the colour encoded which day of the week a cell was rather than how much sold on
            // it. And its ramp is `1 - value/max` toward black, which against one record day put
            // every ordinary day within a few percent of black and of each other. Both are fixed by
            // the explicit bands below; leaving shades on as well would have them fight.
            enableShades: false,
            colorScale: {
              ranges: heatmapRanges(cfg.series, this.theme.isDark() ? HEATMAP_DARK : HEATMAP_LIGHT),
            },
          },
        },
        // Off because the ranges carry no names — ApexCharts would draw five blank swatches. The
        // ramp reads as "darker is busier" without a key, and the tooltip gives the number.
        legend: { show: false },
        xaxis: {
          type: 'category',
          axisBorder: axisLine,
          axisTicks: axisLine,
          labels: cfg.xLabel ? { formatter: (value: string) => cfg.xLabel!(value) } : {},
          tooltip: { enabled: false },
        },
      };
    }

    // Several series over one x axis. Kept first because the other two branches both read `data`,
    // which this shape does not carry.
    if ('series' in cfg) {
      const labelled = cfg.labelSeries ?? (cfg.series.length === 1 ? [0] : []);
      const area = type === 'area';
      const palette = this.theme.isDark() ? CATEGORICAL_DARK : CATEGORICAL_LIGHT;
      const benchmark = this.theme.isDark() ? BENCHMARK_DARK : BENCHMARK_LIGHT;

      // On a bar chart a benchmark takes the neutral and the subjects take the palette in their own
      // order — so the series the reader is asked to look at is hue one whether or not a benchmark
      // was listed ahead of it.
      let subject = 0;

      return {
        ...base,
        chart: { ...base.chart, ...(cfg.zoomable ? ZOOM : {}) },
        colors:
          type === 'bar'
            ? cfg.series.map((s) =>
                s.comparison ? benchmark : palette[subject++ % palette.length],
              )
            : palette,
        // 3px: thin enough that seven crossing lines don't read as a solid ribbon, thick enough
        // to stay visible next to the 2px grid lines. 2px measured too close to the grid weight —
        // a crossing was hard to tell from the gridline under it.
        stroke: {
          width: 3,
          ...(area && { dashArray: cfg.series.map((s) => (s.comparison ? 6 : 0)) }),
        },
        // Per series rather than one setting for the card, and that is not a refinement: a
        // *gradient* fill on a line series gradients its **stroke**, so a single global
        // `type: 'gradient'` would fade the comparison line out along its own length instead of
        // leaving it a flat dashed rule.
        ...(area && {
          fill: {
            type: cfg.series.map((s) => (s.comparison ? 'solid' : 'gradient')),
            // Near-transparent by the axis. The fill exists to give the line a body — an opaque
            // wedge under it would bury the grid, the comparison line and its own data labels.
            gradient: {
              shadeIntensity: 1,
              opacityFrom: 0.45,
              opacityTo: 0.02,
              stops: [0, 90, 100],
            },
          },
        }),
        series: area
          ? cfg.series.map(({ name, data, comparison }) =>
              comparison ? { name, data, type: 'line' } : { name, data },
            )
          : cfg.series,
        xaxis: {
          categories: cfg.categories,
          axisBorder: axisLine,
          axisTicks: axisLine,
          ...thinTicks(cfg.categories.length),
        },
        yaxis: { labels: { formatter: this.format } },
        // Defaulting to none is legibility rather than taste: `bar` inherits ApexCharts' global
        // `enabled: true`, which on a twelve-month chart split seven ways prints eighty-four
        // numbers over marks too small to hold them.
        //
        // Dropped outright on a narrow screen — see {@link DENSE_LABELS}. Bars are exempt: their
        // label belongs to a column wide enough to have earned it, and ApexCharts hides the ones
        // that overflow anyway, which is exactly what it cannot do for a label floating on a line.
        dataLabels: {
          enabled:
            labelled.length > 0 &&
            !(this.narrow() && type !== 'bar' && cfg.categories.length > DENSE_LABELS),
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
      : cfg.horizontal && type === 'bar'
        ? {
            ...base,
            series: [{ name: cfg.title, data: cfg.data.map((d) => d.value) }],
            plotOptions: {
              ...base.plotOptions,
              bar: { ...base.plotOptions?.bar, horizontal: true },
            },
            // Sideways, the categories run down the y axis and the values along the x axis: the formatter
            // goes with the values, and the names keep their own text.
            xaxis: {
              categories: cfg.data.map((d) => d.label),
              axisBorder: axisLine,
              axisTicks: axisLine,
              // Four steps: the bars carry their own figures, and a phone ran "0 100 200 300 400 500" into one word.
              tickAmount: 4,
              labels: { formatter: (value: string) => this.format(Number(value)) },
            },
            yaxis: {},
            dataLabels: { formatter: (val) => (typeof val === 'number' ? this.format(val) : '') },
          }
        : {
            ...base,
            series: [{ name: cfg.title, data: cfg.data.map((d) => d.value) }],
            xaxis: {
              categories: cfg.data.map((d) => d.label),
              axisBorder: axisLine,
              axisTicks: axisLine,
              ...thinTicks(cfg.data.length),
            },
            yaxis: { labels: { formatter: this.format } },
            // `bar` prints the raw value on every column — it inherits the global `enabled: true`,
            // unlike `line`, whose own defaults switch data labels off and ignore this.
            dataLabels: { formatter: (val) => (typeof val === 'number' ? this.format(val) : '') },
          };
  });
}
