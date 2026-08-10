import {
  afterRenderEffect,
  Component,
  computed,
  ElementRef,
  inject,
  input,
  viewChild,
} from '@angular/core';
import { ThemeManager } from '@core/theme';
// Type-only, so it is erased at build and pulls nothing into this module's graph — see below.
import type { ApexOptions, default as ApexCharts } from 'apexcharts';
import { Card } from 'primeng/card';

let apexCharts: Promise<typeof ApexCharts> | undefined;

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

export interface ChartDataPoint {
  label: string;
  value: number;
}

export interface ChartCardConfig {
  title: string;
  data: ChartDataPoint[];
  /** Defaults to `line`. */
  type?: 'line' | 'bar' | 'donut';
}

/**
 * Reusable chart card.
 *
 * Drives ApexCharts directly rather than through `ng-apexcharts`, whose API is one `@Input` per
 * option group — twenty bindings to spread a single computed object back across. The only thing the
 * wrapper really buys is destroying the chart on teardown, which is one line here.
 *
 * **Nothing about how the chart looks is set in this file.** No colours, no fonts, no sizes, no
 * formatters — ApexCharts' own defaults draw all of it. The single option here is `theme.mode`,
 * which picks between the two schemes ApexCharts already ships; without it the axis and legend text
 * stays near-black and disappears against the dark surface.
 */
@Component({
  selector: 'app-chart-card',
  imports: [Card],
  templateUrl: './chart-card.html',
})
export class ChartCard {
  readonly config = input.required<ChartCardConfig>();

  private readonly plot = viewChild.required<ElementRef<HTMLElement>>('plot');
  private readonly theme = inject(ThemeManager);

  constructor() {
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
      mixedReadWrite: (onCleanup) => {
        // Read both signals synchronously — this callback is the tracking context, so a read after
        // the await below would not register as a dependency and the chart would stop rebuilding.
        const host = this.plot().nativeElement;
        const options = this.options();

        let disposed = false;
        let chart: ApexCharts | undefined;
        // Settles when the current render is done. Teardown chains off it rather than destroying
        // outright: `destroy()` called mid-`render()` leaves the first SVG in the host and the next
        // run draws a second one beside it. `disposed` only guards the window *before* construction.
        let drawn: Promise<unknown> = Promise.resolve();

        void loadApexCharts()
          .then((ApexCharts) => {
            // The cleanup can win the race on a fast navigation away; without this the chart would
            // be built into a detached element and never destroyed.
            if (disposed) return undefined;
            // Rebuild rather than patch: the store filter swaps the whole dataset *and* its labels,
            // and these are small enough that a fresh instance is cheaper than reconciling one.
            chart = new ApexCharts(host, options);
            drawn = Promise.resolve(chart.render());
            return drawn;
          })
          // The failure is already surfaced by `loadApexCharts`; swallowing the echo here keeps one
          // bad chunk from raising an unhandled rejection per card.
          .catch(() => undefined);

        // Runs before the next run *and* on destroy, so one handler covers the rebuild and the
        // teardown. ApexCharts needs it: a second instance on the same element duplicates the chart.
        onCleanup(() => {
          disposed = true;
          void drawn.finally(() => chart?.destroy());
        });
      },
    });
  }

  private readonly options = computed<ApexOptions>(() => {
    const cfg = this.config();
    const type = cfg.type ?? 'line';

    const base: ApexOptions = {
      // `height` fills the template's sized box; everything else about how this draws — palette,
      // font, labels, legend, tooltips — is left to ApexCharts' own defaults.
      chart: { type, height: '100%' },
      theme: { mode: this.theme.isDark() ? 'dark' : 'light' },
    };

    // A donut takes flat values plus a parallel `labels` array; an axis chart takes named series
    // with its labels on the x axis. Passing either shape to the other renders nothing.
    return type === 'donut'
      ? { ...base, series: cfg.data.map((d) => d.value), labels: cfg.data.map((d) => d.label) }
      : {
          ...base,
          series: [{ name: cfg.title, data: cfg.data.map((d) => d.value) }],
          xaxis: { categories: cfg.data.map((d) => d.label) },
        };
  });
}
