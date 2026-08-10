import { formatNumber } from '@angular/common';
import { HttpContext } from '@angular/common/http';
import { Component, computed, inject, LOCALE_ID, model } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import type { StoreDto, TenantReportDto } from '@core/api/models';
import { ReportsService } from '@core/api/reports/reports.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { SUPPRESS_ERRORS } from '@core/interceptors';
import { formatGrams } from '@shared/pipes/gram.pipe';
import { ChartCard, ChartCardConfig, PageHeader, SummaryCard, SummaryCardData } from '@shared/ui';
import { MessageModule } from 'primeng/message';
import { SelectModule } from 'primeng/select';
import { SkeletonModule } from 'primeng/skeleton';
import { DistributionTable } from './distribution-table/distribution-table';
import { PurityTable } from './purity-table/purity-table';

/**
 * TenantAdmin Reports Dashboard Component
 *
 * Displays product statistics and distributions by:
 * - Purity (karat) level
 * - Category
 * - Store
 *
 * Supports filtering by store (all stores or specific store).
 */
@Component({
  selector: 'app-reports',
  imports: [
    FormsModule,
    PageHeader,
    SummaryCard,
    ChartCard,
    PurityTable,
    DistributionTable,
    MessageModule,
    SelectModule,
    SkeletonModule,
  ],
  templateUrl: './reports.html',
})
export class Reports {
  private readonly api = inject(ReportsService);
  private readonly lookupData = inject(LookupData);
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  /** Card subtitles are plain strings, so they miss the gram pipe — format them here instead. */
  private readonly grams = (value: number) => formatGrams(value, this.locale);

  /**
   * Purity is rendered from the numeric karat, not from a server-supplied string: gold reads as
   * karat ("14 Ayar" / "14K"), silver as a millesimal mark ("925"), and both follow the active
   * language. The API deliberately sends no display label — it cannot know the caller's locale.
   */
  private readonly purityLabel = (purity: number, metal: 'gold' | 'silver') =>
    this.t(metal === 'gold' ? 'reports.purityLabelGold' : 'reports.purityLabelSilver', {
      value: purity,
    });

  // ============================================================
  // State
  // ============================================================

  selectedStoreId = model<number | undefined>(undefined);
  stores = this.lookupData.stores;

  // Store options for dropdown (all stores + individual stores)
  storeOptions = computed<{ label: string; value: number | undefined }[]>(() => [
    { label: this.t('reports.allStores'), value: undefined },
    ...this.stores().map((s: StoreDto) => ({ label: s.name, value: s.id })),
  ]);

  // ============================================================
  // Data Loading
  // ============================================================

  reportResource = rxResource<TenantReportDto, { storeId: number | undefined }>({
    params: () => ({ storeId: this.selectedStoreId() }),
    stream: ({ params }) =>
      this.api.getTenantReport(
        { StoreId: params.storeId },
        { context: new HttpContext().set(SUPPRESS_ERRORS, 'all') },
      ),
  });

  // `hasValue()` guard: reading `value()` of an errored resource THROWS (ResourceValueError). The
  // errors here are suppressed on purpose so the page can show `hasError()` inline — an unguarded
  // read would throw out of the cards instead, and the inline state would never be reached.
  report = computed(() => (this.reportResource.hasValue() ? this.reportResource.value() : null));
  isLoading = computed(() => this.reportResource.isLoading());
  hasError = computed(() => this.reportResource.error() !== undefined);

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
      {
        title: this.t('reports.totalFixedCost'),
        value: r.totalFixedCostProducts,
        subtitle: this.t('reports.activeProducts'),
        icon: 'pi-tag',
        iconColor: 'help',
      },
    ];
  });

  // ============================================================
  // Chart Configurations
  // ============================================================

  goldPurityChartConfig = computed<ChartCardConfig | null>(() => {
    const r = this.report();
    if (!r || r.goldPurityDistribution.length === 0) return null;

    return {
      title: this.t('reports.goldPurityDistribution'),
      data: r.goldPurityDistribution.map((p) => ({
        label: this.purityLabel(p.purity, 'gold'),
        value: p.productCount,
      })),
      type: 'donut',
    };
  });

  silverPurityChartConfig = computed<ChartCardConfig | null>(() => {
    const r = this.report();
    if (!r || r.silverPurityDistribution.length === 0) return null;

    return {
      title: this.t('reports.silverPurityDistribution'),
      data: r.silverPurityDistribution.map((p) => ({
        label: this.purityLabel(p.purity, 'silver'),
        value: p.productCount,
      })),
      type: 'donut',
    };
  });

  categoryChartConfig = computed<ChartCardConfig | null>(() => {
    const r = this.report();
    if (!r || r.categoryDistribution.length === 0) return null;

    return {
      title: this.t('reports.categoryDistribution'),
      data: r.categoryDistribution.map((c) => ({
        label: c.categoryName,
        value: c.productCount,
      })),
      type: 'bar',
    };
  });

  storeChartConfig = computed<ChartCardConfig | null>(() => {
    const r = this.report();
    if (!r || r.storeDistribution.length === 0 || this.selectedStoreId() !== undefined) return null;

    return {
      title: this.t('reports.storeDistribution'),
      data: r.storeDistribution.map((s) => ({
        label: s.storeName,
        value: s.productCount,
      })),
      type: 'bar',
    };
  });

  /**
   * Whether the charts section has anything to show. Every chart config is independently nullable
   * (a store with no silver, a single-store view that hides the store breakdown), so the section
   * heading has to be gated on the same condition as the grid — otherwise a tenant with no chartable
   * data gets a heading over empty space.
   */
  hasCharts = computed(
    () =>
      !!this.goldPurityChartConfig() ||
      !!this.silverPurityChartConfig() ||
      !!this.categoryChartConfig() ||
      !!this.storeChartConfig(),
  );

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

  categoryTableData = computed(() => [...(this.report()?.categoryDistribution ?? [])]);

  storeTableData = computed(() => [...(this.report()?.storeDistribution ?? [])]);

  // Silver columns render only when the tenant actually holds silver stock — an
  // all-gold jeweler keeps 4-column tables instead of staring at two empty columns.
  hasSilver = computed(() => (this.report()?.silverPurityDistribution.length ?? 0) > 0);

  weightlessProducts = computed(() => this.report()?.totalWeightlessProducts ?? 0);

  // Transloco interpolates raw values, so the count is formatted here rather than in the template.
  weightlessProductsLabel = computed(() =>
    formatNumber(this.weightlessProducts(), this.locale, '1.0-0'),
  );

  // Show store tab only when viewing all stores
  showStoreTab = computed(() => this.selectedStoreId() === undefined);
}
