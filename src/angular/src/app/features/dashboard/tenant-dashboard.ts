import { formatNumber } from '@angular/common';
import { HttpContext } from '@angular/common/http';
import { Component, computed, inject, LOCALE_ID, model } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import type { SalesReportDto, StoreDto, TenantReportDto } from '@core/api/models';
import { ReportsService } from '@core/api/reports/reports.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { SUPPRESS_ERRORS } from '@core/interceptors';
import { formatGrams } from '@shared/money';
import {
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
import { ButtonModule } from 'primeng/button';
import { MessageModule } from 'primeng/message';
import { SelectModule } from 'primeng/select';
import { SkeletonModule } from 'primeng/skeleton';
import { Tooltip } from 'primeng/tooltip';
import { CardGrid } from './card-grid';
import { DistributionTable } from './distribution-table/distribution-table';
import { purityLabel } from './purity-label';
import { PurityTable } from './purity-table/purity-table';
import { SalesPanel } from './sales-panel/sales-panel';
import { computeCoverage } from './stock-coverage';
import { StockAgePanel } from './stock-age-panel/stock-age-panel';
import { SupplyTable } from './supply-table/supply-table';
import { TodoStrip } from './todo-strip/todo-strip';

/**
 * The TenantAdmin landing page.
 *
 * Reached through `/home`, not a route of its own: `Home` branches on role and defers this
 * component, so a StoreStaff or StockOfficer never downloads it. Everything a TenantAdmin used to
 * find under "Yönetim → Raporlar" lives here now — that menu entry and the `/admin/reports` route
 * are gone, and the app has one landing page instead of a stub plus a report.
 *
 * Today it shows the inventory half: product statistics and distributions by purity, category and
 * store, filterable to a single store.
 */
@Component({
  selector: 'app-tenant-dashboard',
  imports: [
    ButtonModule,
    CardGrid,
    ChartCard,
    DistributionTable,
    EmptyState,
    FormsModule,
    LoadError,
    MessageModule,
    PageHeader,
    PurityTable,
    SalesPanel,
    SelectModule,
    SkeletonModule,
    StockAgePanel,
    SummaryCard,
    SupplyTable,
    TodoStrip,
    Tooltip,
  ],
  templateUrl: './tenant-dashboard.html',
})
export class TenantDashboard {
  private readonly api = inject(ReportsService);
  private readonly lookupData = inject(LookupData);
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
  // State
  // ============================================================

  selectedStoreId = model<number | undefined>(undefined);
  stores = this.lookupData.stores;

  /**
   * The store filter as the rest of the page reads it — "no store" is always `undefined`, never null.
   *
   * `p-select` writes whatever its option carries, and "Tüm Mağazalar" carries `undefined`; but the
   * `showClear` X this used to have wrote `null` instead, which is a *third* state the model's own
   * type does not admit. Everything downstream tested `!== undefined`, so clearing the filter left
   * the page believing it was still narrowed to one store: the sales section's dimension selector
   * kept "Mağaza" hidden with no way to bring it back. The X is gone — an explicit "all stores"
   * option is the honest control, and two ways to say the same thing is how they disagreed — and
   * this normalises what any writer can still put in the model.
   */
  private readonly storeId = computed(() => this.selectedStoreId() ?? undefined);

  // Store options for dropdown (all stores + individual stores)
  storeOptions = computed<{ label: string; value: number | undefined }[]>(() => [
    { label: this.t('reports.allStores'), value: undefined },
    ...this.stores().map((s: StoreDto) => ({ label: s.name, value: s.id })),
  ]);

  // ============================================================
  // Data Loading
  // ============================================================

  reportResource = rxResource<TenantReportDto, { storeId: number | undefined }>({
    params: () => ({ storeId: this.storeId() }),
    stream: ({ params }) =>
      this.api.getTenantReport(
        { StoreId: params.storeId },
        { context: new HttpContext().set(SUPPRESS_ERRORS, 'all') },
      ),
  });

  // The sales half. A second resource rather than a wider first one: the two are cached under
  // different tags on the server — entering stock all afternoon must not keep the sales figures
  // cold — and each section renders its own loading and error state, so one being down leaves the
  // other on screen.
  salesResource = rxResource<SalesReportDto, { storeId: number | undefined }>({
    params: () => ({ storeId: this.storeId() }),
    stream: ({ params }) =>
      this.api.getSalesReport(
        { StoreId: params.storeId },
        { context: new HttpContext().set(SUPPRESS_ERRORS, 'all') },
      ),
  });

  // `hasValue()` guard: reading `value()` of an errored resource THROWS (ResourceValueError). The
  // errors here are suppressed on purpose so the page can show `hasError()` inline — an unguarded
  // read would throw out of the cards instead, and the inline state would never be reached.
  // Loading is not wrapped: it is already a signal on the resource, which the template reads
  // directly. Only the two transforms below earn a computed of their own.
  report = computed(() => (this.reportResource.hasValue() ? this.reportResource.value() : null));
  hasError = computed(() => this.reportResource.error() !== undefined);

  sales = computed(() => (this.salesResource.hasValue() ? this.salesResource.value() : null));
  salesHasError = computed(() => this.salesResource.error() !== undefined);

  /**
   * Whether either half is in flight — the header's refresh button spins and disables on this.
   * Deliberately one flag for two resources: the button reloads both, so it stays busy until the
   * slower of them lands rather than re-enabling while half the page is still skeletons.
   */
  protected readonly isRefreshing = computed(
    () => this.reportResource.isLoading() || this.salesResource.isLoading(),
  );

  /**
   * Both reports are cached server-side under separate tags, dropped by the mutations that
   * invalidate them — so this picks up a sale another user recorded, and otherwise re-serves the
   * warm copy. That is the point: no cache-busting parameter, or every click would recompute the
   * whole aggregation from the database.
   */
  protected refresh(): void {
    this.reportResource.reload();
    this.salesResource.reload();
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
        iconColor: 'primary',
      },
      {
        title: this.t('reports.totalPureGold'),
        value: r.totalPureGoldGrams,
        valueKind: 'weight',
        subtitle: this.t('reports.grossWeightSubtitle', {
          value: this.grams(r.totalGrossGoldGrams),
        }),
        icon: 'pi-chart-bar',
        iconColor: 'success',
      },
      // A store that carries no silver gets no silver card: an all-zero row reads as a broken
      // figure rather than as "none", and it costs a quarter of the strip to say nothing.
      ...(r.totalPureSilverGrams
        ? [
            {
              title: this.t('reports.totalPureSilver'),
              value: r.totalPureSilverGrams,
              valueKind: 'weight' as const,
              subtitle: this.t('reports.grossWeightSubtitle', {
                value: this.grams(r.totalGrossSilverGrams),
              }),
              icon: 'pi-chart-bar',
              iconColor: 'info' as const,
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
              iconColor: 'help' as const,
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

  weightlessProducts = computed(() => this.report()?.totalWeightlessProducts ?? 0);

  // Transloco interpolates raw values, so the count is formatted here rather than in the template.
  weightlessProductsLabel = computed(() =>
    formatNumber(this.weightlessProducts(), this.locale, '1.0-0'),
  );

  /**
   * Whether the page is narrowed to one store — which empties the sales report's `byStore` series
   * and leaves the store table with a single row to draw. See {@link storeId} for why this reads the
   * normalized signal rather than the filter model.
   */
  isStoreFiltered = computed(() => this.storeId() !== undefined);
}
