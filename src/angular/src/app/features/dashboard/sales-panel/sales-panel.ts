import { formatDate } from '@angular/common';
import { Component, computed, inject, input, linkedSignal, LOCALE_ID } from '@angular/core';
import { FormsModule } from '@angular/forms';
import type {
  SalesMonthDto,
  SalesReportDto,
  SalesSeriesDto,
  TenantReportDto,
} from '@core/api/models';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { mediaQuerySignal } from '@core/utils/media-query.signal';
import { ChartCard, MultiSeriesConfig, SummaryCard, SummaryCardData } from '@shared/ui';
import { MessageModule } from 'primeng/message';
import { SelectButtonModule } from 'primeng/selectbutton';
import { ChartSeriesRow, foldForChart } from '../chart-series-fold';
import { metalOfPurity, purityLabel } from '../purity-label';
import { RankingMetric, RankingRow, RankingTable } from '../ranking-table/ranking-table';

/** What the month × dimension chart splits each column by. */
type SalesDimension = 'purity' | 'category' | 'store' | 'seller';

/**
 * What the charts measure. Money is deliberately absent — see the dashboard plan. The same three
 * the ranking table beneath them switches between, so they are one type: the panel hands its
 * selection straight to that table.
 */
type SalesMetric = RankingMetric;

/**
 * How few sales make the section a lie rather than a report. Under this, one return swings every
 * percentage and the trend line is a spike beside eleven zeros.
 */
const MIN_SALES = 10;

const MONTH_VALUE: Record<SalesMetric, (m: SalesMonthDto) => number> = {
  count: (m) => m.saleCount,
  gold: (m) => m.pureGoldGrams,
  silver: (m) => m.pureSilverGrams,
};

/** A dimension row's window total in the selected metric — what the ranking table's shares divide by. */
const SERIES_TOTAL: Record<SalesMetric, (s: SalesSeriesDto) => number> = {
  count: (s) => s.totalSaleCount,
  gold: (s) => s.totalPureGoldGrams,
  silver: (s) => s.totalPureSilverGrams,
};

const DIMENSION_SERIES: Record<SalesDimension, (r: SalesReportDto) => SalesSeriesDto[]> = {
  purity: (r) => r.byPurity,
  category: (r) => r.byCategory,
  store: (r) => r.byStore,
  seller: (r) => r.bySeller,
};

const CHART_SERIES_MONTHS: Record<SalesMetric, (r: ChartSeriesRow) => number[]> = {
  count: (r) => r.monthlySaleCounts,
  gold: (r) => r.monthlyPureGoldGrams,
  silver: (r) => r.monthlyPureSilverGrams,
};

/**
 * The sales half of the tenant dashboard: how the year went and what sold.
 *
 * **Everything here is arithmetic on data already in hand.** The report carries all three metrics
 * and all four dimensions in one response, so both selectors are pure client state — switching them
 * issues no request. Only the store filter, which lives on the parent, refetches.
 *
 * **Windows.** The response holds 24 months. The newer 12 are plotted and every headline covers
 * them; the older 12 exist to compare against. Jewelry is seasonal — wedding season, Ramadan, New
 * Year — so month-over-month reads as noise. The badges therefore compare a full year against the
 * full year before it, which is stronger than the same-month-last-year comparison it replaces: no
 * partial current month, and every season counted once on both sides.
 */
@Component({
  selector: 'app-sales-panel',
  imports: [FormsModule, MessageModule, SelectButtonModule, SummaryCard, ChartCard, RankingTable],
  templateUrl: './sales-panel.html',
})
export class SalesPanel {
  readonly sales = input.required<SalesReportDto>();

  /** The inventory half, only for {@link hasSilver}. Null while it is still loading or errored. */
  readonly inventory = input.required<TenantReportDto | null>();

  /** True when the parent narrowed to one store, which empties `byStore`. */
  readonly storeFiltered = input.required<boolean>();

  private readonly lookup = inject(LookupData);
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  /**
   * Tailwind's `lg` (1024px), not `NavigationStore.isMobile`'s 768px — the two selectors' floating
   * pill wants a different threshold than the sidebar's drawer/rail switch: `small` up to and
   * including tablet, where it shares the viewport with the drawer's tap targets, and PrimeNG's
   * normal size only once there is a full desktop rail's worth of room either side.
   */
  private readonly isLargeScreen = mediaQuerySignal('(min-width: 1024px)');

  protected readonly selectorSize = computed<'small' | undefined>(() =>
    this.isLargeScreen() ? undefined : 'small',
  );

  // ============================================================
  // Selectors
  // ============================================================

  /**
   * `linkedSignal`, not `signal`: picking a single store empties `byStore`, and a dimension left
   * pointing at it would render an empty chart with no way back to a populated one.
   */
  readonly dimension = linkedSignal<boolean, SalesDimension>({
    source: () => this.storeFiltered(),
    computation: (filtered, previous) =>
      filtered && previous?.value === 'store' ? 'category' : (previous?.value ?? 'category'),
  });

  /** Same guard for the metric a silver-free tenant should never be left holding. */
  readonly metric = linkedSignal<boolean, SalesMetric>({
    source: () => this.hasSilver(),
    computation: (hasSilver, previous) =>
      !hasSilver && previous?.value === 'silver' ? 'count' : (previous?.value ?? 'count'),
  });

  /** Silver rows are dropped app-wide for an all-gold jeweler rather than shown as zeros. */
  protected readonly hasSilver = computed(
    () =>
      this.sales().totalPureSilverGrams > 0 || (this.inventory()?.totalPureSilverGrams ?? 0) > 0,
  );

  protected readonly dimensionOptions = computed(() =>
    (['category', 'purity', 'store', 'seller'] as const)
      .filter((value) => value !== 'store' || !this.storeFiltered())
      .map((value) => ({ value, label: this.t(`reports.dimension.${value}`) })),
  );

  protected readonly metricOptions = computed(() =>
    (['count', 'gold', 'silver'] as const)
      .filter((value) => value !== 'silver' || this.hasSilver())
      .map((value) => ({ value, label: this.t(`reports.metric.${value}`) })),
  );

  // ============================================================
  // Windows
  // ============================================================

  /** The plotted half: the most recent 12 buckets. */
  private readonly current = computed(() => this.sales().monthly.slice(-12));

  /** The comparison half: the 12 before those, index-aligned with {@link current}. */
  private readonly previous = computed(() => this.sales().monthly.slice(0, -12));

  /**
   * Month names come from the client, never the server: the response is cached per tenant rather
   * than per language, so a server-formatted month would serve the first caller's language to the
   * whole tenant for a quarter of an hour.
   *
   * Formatted in UTC because the buckets are UTC calendar months — letting the browser's zone apply
   * would push the first of the month into the previous one west of Greenwich.
   */
  protected readonly monthLabels = computed(() =>
    this.current().map((m) =>
      formatDate(Date.UTC(m.year, m.month - 1, 1), 'MMM yy', this.locale, 'UTC'),
    ),
  );

  /**
   * Below this the section is replaced by an explanation — see {@link MIN_SALES}.
   *
   * Measured over {@link current} and not the whole 24-month response, because that is the window
   * every figure below it covers: the server's scalar totals, the ranking table's shares and the
   * near trend line are all the displayed twelve. A shop that sold well in the older half and
   * nothing since would otherwise clear this gate and then render zeros throughout — the exact state
   * the gate exists to catch.
   */
  protected readonly isCollecting = computed(() => {
    const months = this.current();
    const sold = months.reduce((sum, m) => sum + m.saleCount, 0);

    // A second active month is the cheapest proxy for "more than a month of history": every sale
    // landing in one bucket means at most 31 days of it, however many there are.
    return sold < MIN_SALES || months.filter((m) => m.saleCount > 0).length < 2;
  });

  // ============================================================
  // Headline
  // ============================================================

  protected readonly summaryCards = computed<SummaryCardData[]>(() => {
    const report = this.sales();
    const badgeLabel = this.t('reports.vsPreviousYear');
    const window = this.t('reports.last12Months');

    const card = (
      title: string,
      value: number,
      metric: SalesMetric,
      icon: string,
      iconColor: SummaryCardData['iconColor'],
    ): SummaryCardData => {
      const before = this.previous().reduce((sum, m) => sum + MONTH_VALUE[metric](m), 0);
      const change = this.percentChange(value, before);

      return {
        title,
        value,
        valueKind: metric === 'count' ? 'count' : 'weight',
        icon,
        iconColor,
        // No baseline, no percentage: a jump from zero is not "+100%", it is a first year.
        ...(change === null
          ? { subtitle: window }
          : { badge: { value: change, label: badgeLabel, kind: 'delta' as const } }),
      };
    };

    return [
      card(
        this.t('reports.soldCount'),
        report.totalSaleCount,
        'count',
        'pi-shopping-cart',
        'primary',
      ),
      card(
        this.t('reports.soldGold'),
        report.totalPureGoldGrams,
        'gold',
        'pi-chart-bar',
        'success',
      ),
      ...(this.hasSilver()
        ? [
            card(
              this.t('reports.soldSilver'),
              report.totalPureSilverGrams,
              'silver',
              'pi-chart-bar',
              'info',
            ),
          ]
        : []),
      ...(report.averageDaysToSell === null || report.averageDaysToSell === undefined
        ? []
        : [
            {
              // No delta badge here on purpose: fewer days is better, so a falling number would
              // draw a red down arrow for the best thing that can happen to a jeweler's stock.
              title: this.t('reports.avgDaysToSell'),
              value: report.averageDaysToSell,
              subtitle: window,
              icon: 'pi-clock',
              iconColor: 'help' as const,
            },
          ]),
    ];
  });

  /** Null when there is nothing to compare against — the caller shows a plain subtitle instead. */
  private percentChange(current: number, before: number): number | null {
    return before === 0 ? null : ((current - before) / before) * 100;
  }

  // ============================================================
  // Charts
  // ============================================================

  /**
   * The plotted window over the one before it, on the same axis. The two lines share the x labels
   * deliberately: laid on top of each other the seasonal curve cancels out and what is left is the
   * real difference. A point under "Jun 26" therefore reads as June 2026 on the near line and June
   * 2025 on the far one — which is why the series are named for their windows.
   *
   * Values are printed on the near line only. Labelling both would put two numbers at every x
   * position, overlapping wherever the lines cross; the far line stays one crosshair away.
   */
  protected readonly trendConfig = computed<MultiSeriesConfig>(() => {
    const value = MONTH_VALUE[this.metric()];

    return {
      title: this.t('reports.trendTitle', { metric: this.t(`reports.metric.${this.metric()}`) }),
      type: 'line',
      categories: this.monthLabels(),
      labelSeries: [0],
      series: [
        { name: this.t('reports.last12Months'), data: this.current().map(value) },
        // Kept even when it is flat on zero. That reads as clutter, but it is the honest picture for
        // a shop in its first year — and a line that appears only once there is history to show
        // would leave the reader unsure whether the comparison is missing or merely empty.
        { name: this.t('reports.previous12Months'), data: this.previous().map(value) },
      ],
    };
  });

  /**
   * One line per value of the chosen dimension, over the same twelve months as the trend above.
   *
   * Lines rather than stacked columns, which is a trade taken deliberately: a stack shows the mix
   * *and* the monthly total in one shape, but no single band can be followed by eye because every
   * band's baseline moves with the ones under it. Separate lines give up the total — the chart above
   * already carries it — and buy back the comparison this chart exists for: which category is
   * pulling ahead, and since when.
   *
   * Values are not printed on any line here. At up to seven series over twelve months that would be
   * eighty-four numbers over crossing lines; the crosshair reports all seven at once instead.
   */
  protected readonly mixConfig = computed<MultiSeriesConfig>(() => {
    const months = CHART_SERIES_MONTHS[this.metric()];

    return {
      title: this.t('reports.mixTitle', {
        dimension: this.t(`reports.dimension.${this.dimension()}`),
        metric: this.t(`reports.metric.${this.metric()}`),
      }),
      type: 'line',
      // Up to seven crossing lines need more vertical room than the trend chart's two — the default
      // height crowded the legend against the lowest lines.
      tall: true,
      // The one chart on the page worth zooming: seven lines crossing each other, where narrowing
      // to a quarter is the clearest way to read their order at a given month. The trend chart above
      // carries two lines and needs no such help.
      zoomable: true,
      categories: this.monthLabels(),
      series: this.chartRows().map((row) => ({
        name: row.label,
        data: months(row).slice(-12),
      })),
    };
  });

  /**
   * The chart's own top-6-plus-"Diğer" reduction — see `MAX_CHART_SERIES` in `chart-series-fold.ts`.
   * The ranking table reads {@link dimensionRows} directly and shows every row; only this chart
   * needs fewer, so the fold lives in a pure function this component just labels and calls.
   */
  private readonly chartRows = computed<ChartSeriesRow[]>(() =>
    foldForChart(
      this.dimensionRows().map((row) => ({ ...row, label: this.seriesLabel(row) })),
      this.dimension() === 'purity',
      this.t('reports.other'),
    ),
  );

  // ============================================================
  // Ranking
  // ============================================================

  private readonly dimensionRows = computed(() => DIMENSION_SERIES[this.dimension()](this.sales()));

  protected readonly rankingRows = computed<RankingRow[]>(() => {
    const rows = this.dimensionRows();
    const salesValue = SERIES_TOTAL[this.metric()];
    const soldTotal = rows.reduce((sum, r) => sum + salesValue(r), 0);

    const share = (part: number, whole: number) => (whole === 0 ? 0 : (part / whole) * 100);

    return rows.map((row) => ({
      label: this.seriesLabel(row),
      // Gated on the dimension: the server only ever sets this on the seller series, but the flag
      // rides the same DTO the other three dimensions use, and a category cannot resign.
      isDeleted: this.dimension() === 'seller' && row.isDeleted,
      saleCount: row.totalSaleCount,
      pureGoldGrams: row.totalPureGoldGrams,
      pureSilverGrams: row.totalPureSilverGrams,
      salesSharePercent: share(salesValue(row), soldTotal),
      averageDaysToSell: row.averageDaysToSell ?? null,
    }));
  });

  // ============================================================
  // Labels
  // ============================================================

  /**
   * The server sends only what it can without knowing the language: a store name, a seller's
   * snapshot name, a category *code*, a purity number. Everything readable is resolved here.
   */
  private seriesLabel(row: SalesSeriesDto): string {
    switch (this.dimension()) {
      case 'purity': {
        if (row.id === null || row.id === undefined) return this.t('reports.noPurity');

        // Only the number is on hand here, so the metal is derived from it — the inventory half of
        // the dashboard knows which list a row came from and passes it instead.
        return purityLabel(this.t, row.id, metalOfPurity(row.id));
      }
      case 'category':
        // Falls back to the code the server sent when the category list has not loaded yet.
        return (
          (row.id == null ? undefined : this.lookup.getCategoryById(row.id)?.name) ?? row.label
        );
      case 'seller':
        // MarkAsSoldCommand snapshots an empty string for a user with no name on file.
        return row.label.trim() || this.t('reports.unknownSeller');
      default:
        return row.label;
    }
  }
}
