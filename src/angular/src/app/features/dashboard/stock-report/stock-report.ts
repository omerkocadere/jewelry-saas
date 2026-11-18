import { formatNumber } from '@angular/common';
import { Component, computed, inject, LOCALE_ID } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import type { TenantReportDto } from '@core/api/models';
import { ReportsService } from '@core/api/reports/reports.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { valueOr } from '@core/utils/resource-value';
import { formatGrams } from '@shared/money';
import {
  CardGrid,
  ChartCard,
  ChartCardConfig,
  ChartDataPoint,
  EmptyState,
  LoadError,
  PageHeader,
  SingleSeriesConfig,
  SummaryCard,
  SummaryCardData,
} from '@shared/ui';
import { SkeletonModule } from 'primeng/skeleton';
import { DistributionTable } from '../distribution-table/distribution-table';
import { purityLabel } from '../purity-label';
import { PurityTable } from '../purity-table/purity-table';
import { ReportScope } from '../report-scope';
import { ReportToolbar } from '../report-toolbar/report-toolbar';
import { StockAgePanel } from '../stock-age-panel/stock-age-panel';
import { computeCoverage } from '../stock-coverage';
import { SupplyTable } from '../supply-table/supply-table';

/**
 * The stock report: what the tenant holds, what has been sitting, and how it is spread.
 *
 * A screen of its own under Raporlar. It was the lower half of the owner's panel, under a day's
 * sales — two questions asked at two different moments, on one page long enough that neither was
 * found. The panel now answers "bugün ne oldu"; this answers "elimde ne var".
 *
 * Narrowed by the same store filter as the other reports (`ReportScope`), so a reader who picked a
 * branch on the panel is still looking at that branch here.
 */
@Component({
  selector: 'app-stock-report',
  imports: [
    CardGrid,
    ChartCard,
    DistributionTable,
    EmptyState,
    LoadError,
    PageHeader,
    PurityTable,
    ReportToolbar,
    SkeletonModule,
    StockAgePanel,
    SummaryCard,
    SupplyTable,
  ],
  templateUrl: './stock-report.html',
})
export class StockReport {
  private readonly api = inject(ReportsService);
  private readonly scope = inject(ReportScope);
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  /** Card subtitles are plain strings, so they miss the gram pipe — format them here instead. */
  private readonly grams = (value: number) => formatGrams(value, this.locale);

  /**
   * Shared with the sales panel — see `purity-label.ts`. The metal is known here rather than
   * derived: the report splits gold and silver into two arrays, so each row's list says which it is.
   */
  private readonly purityLabel = (purity: number, metal: 'gold' | 'silver') =>
    purityLabel(this.t, purity, metal);

  // ============================================================
  // Data Loading
  // ============================================================

  /** @see ReportScope.storeId — "no store" is always `undefined`, never null. */
  private readonly storeId = this.scope.storeId;

  // Toast suppressed: the template shows a failure inline, and without this it would reach the
  // reader twice.
  reportResource = rxResource<TenantReportDto, { storeId: number | undefined }>({
    params: () => ({ storeId: this.storeId() }),
    stream: ({ params }) => this.api.getTenantReport({ StoreId: params.storeId }, suppressErrors()),
  });

  /**
   * The report once there is one, and through a refresh — `reload()` keeps the last answer until
   * the next lands, so the cards, the charts and the tables stay on screen under the spinning
   * button. Another store is another question, and reads null until it is answered.
   */
  report = valueOr(this.reportResource, null);

  /** Ended in a failure. The status, not `error()`, which a retry keeps until it is answered. */
  hasError = computed(() => this.reportResource.status() === 'error');

  /**
   * The report is cached server-side and dropped by the mutations that change it — so this picks up
   * stock another user entered, and otherwise re-serves the warm copy. No cache-busting parameter,
   * or every click would recompute the whole aggregation from the database.
   */
  protected refresh(): void {
    this.reportResource.reload();
  }

  // ============================================================
  // Stock Health
  // ============================================================

  /** Both halves of the coverage question come off the inventory report — see `computeCoverage`. */
  coverageRows = computed(() => {
    const r = this.report();
    return r ? computeCoverage(r.categoryDistribution, r.recentSalesDays) : [];
  });

  /**
   * The same list narrowed to categories that actually hold stock. `categoryDistribution` also
   * carries sold-out categories at `productCount: 0` — the supply table above needs them, since an
   * empty shelf is the most urgent coverage row there is, but a *stock* breakdown does not: a zero
   * bar and a row of dashes say nothing the reader can act on.
   */
  private readonly stockedCategories = computed(() =>
    (this.report()?.categoryDistribution ?? []).filter((c) => c.productCount > 0),
  );

  // ============================================================
  // Summary Cards
  // ============================================================

  summaryCards = computed<SummaryCardData[]>(() => {
    const r = this.report();
    if (!r) return [];

    return [
      {
        title: this.t('reports.totalProducts'),
        value: r.totalProducts,
        subtitle: this.t('reports.activeProducts'),
        icon: 'pi-box',
      },
      {
        title: this.t('reports.totalPureGold'),
        value: r.totalFineCostGoldGrams,
        valueKind: 'weight',
        subtitle: this.t('reports.grossWeightSubtitle', {
          value: this.grams(r.totalGrossGoldGrams),
        }),
        icon: 'pi-chart-bar',
      },
      // A store that carries no silver gets no silver card: an all-zero row reads as a broken
      // figure rather than as "none", and it costs a quarter of the strip to say nothing.
      ...(r.totalFineCostSilverGrams
        ? [
            {
              title: this.t('reports.totalPureSilver'),
              value: r.totalFineCostSilverGrams,
              valueKind: 'weight' as const,
              subtitle: this.t('reports.grossWeightSubtitle', {
                value: this.grams(r.totalGrossSilverGrams),
              }),
              icon: 'pi-chart-bar',
            },
          ]
        : []),
      // Same rule as the silver card above: a tenant that prices everything by weight has zero
      // fixed-cost products, and that zero is a broken-looking card, not a fact worth a tile.
      ...(r.totalFixedCostProducts
        ? [
            {
              title: this.t('reports.totalFixedCost'),
              value: r.totalFixedCostProducts,
              subtitle: this.t('reports.activeProducts'),
              icon: 'pi-tag',
            },
          ]
        : []),
    ];
  });

  // ============================================================
  // Chart Configurations
  // ============================================================

  /** A distribution with nothing in it gets no card at all, rather than an empty chart. */
  private chartConfig(
    titleKey: string,
    points: ChartDataPoint[],
    // The single-series shape specifically, not the whole union: this helper builds `data`, and
    // `heatmap` — which is in `ChartCardConfig['type']` — takes rows of points instead.
    type: SingleSeriesConfig['type'],
  ): ChartCardConfig | null {
    return points.length === 0 ? null : { title: this.t(titleKey), data: points, type };
  }

  /**
   * The distribution charts, in render order. One array rather than four members: the template
   * iterates it, so a fifth distribution is one entry here instead of a computed, an `@if` block and
   * a fifth term in {@link hasCharts}.
   */
  chartConfigs = computed<ChartCardConfig[]>(() => {
    const r = this.report();
    if (!r) return [];

    return [
      this.chartConfig(
        'reports.goldPurityDistribution',
        r.goldPurityDistribution.map((p) => ({
          label: this.purityLabel(p.purity, 'gold'),
          value: p.productCount,
        })),
        'donut',
      ),
      this.chartConfig(
        'reports.silverPurityDistribution',
        r.silverPurityDistribution.map((p) => ({
          label: this.purityLabel(p.purity, 'silver'),
          value: p.productCount,
        })),
        'donut',
      ),
      this.chartConfig(
        'reports.categoryDistribution',
        this.stockedCategories().map((c) => ({ label: c.categoryName, value: c.productCount })),
        'bar',
      ),
      // Nothing to compare when the page is already narrowed to one store.
      this.storeId() !== undefined
        ? null
        : this.chartConfig(
            'reports.storeDistribution',
            r.storeDistribution.map((s) => ({ label: s.storeName, value: s.productCount })),
            'bar',
          ),
    ].filter((config) => config !== null);
  });

  /**
   * Whether the charts section has anything to show. Every chart is independently droppable (a store
   * with no silver, a single-store view that hides the store breakdown), so the section heading has
   * to be gated on the same condition as the grid — otherwise a tenant with no chartable data gets a
   * heading over empty space.
   */
  hasCharts = computed(() => this.chartConfigs().length > 0);

  // ============================================================
  // Table Data (purity tables sort by karat, category/store tables alphabetically)
  // ============================================================

  // The child p-tables own the initial sort (sortField + sortOrder), so these only shape the rows.
  // `.map()` returns a fresh array, so p-table's in-place sort never mutates the resource's data.
  goldPurityTableData = computed(() =>
    (this.report()?.goldPurityDistribution ?? []).map((p) => ({
      ...p,
      label: this.purityLabel(p.purity, 'gold'),
    })),
  );

  silverPurityTableData = computed(() =>
    (this.report()?.silverPurityDistribution ?? []).map((p) => ({
      ...p,
      label: this.purityLabel(p.purity, 'silver'),
    })),
  );

  goldPurityTotalProducts = computed(
    () => this.report()?.goldPurityDistribution.reduce((sum, p) => sum + p.productCount, 0) ?? 0,
  );

  silverPurityTotalProducts = computed(
    () => this.report()?.silverPurityDistribution.reduce((sum, p) => sum + p.productCount, 0) ?? 0,
  );

  categoryTableData = computed(() => [...this.stockedCategories()]);

  storeTableData = computed(() => [...(this.report()?.storeDistribution ?? [])]);

  // Silver columns render only when the tenant actually holds silver stock — an
  // all-gold jeweler keeps 4-column tables instead of staring at two empty columns.
  hasSilver = computed(() => (this.report()?.silverPurityDistribution.length ?? 0) > 0);

  incompleteProducts = computed(() => this.report()?.totalIncompleteProducts ?? 0);

  // Transloco interpolates raw values, so the count is formatted here rather than in the template.
  incompleteProductsLabel = computed(() =>
    formatNumber(this.incompleteProducts(), this.locale, '1.0-0'),
  );

  /** Whether the page is narrowed to one store — which leaves the store table a single row to draw. */
  isStoreFiltered = this.scope.isFiltered;
}
