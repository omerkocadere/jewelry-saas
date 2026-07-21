import { formatNumber } from '@angular/common';
import { HttpContext } from '@angular/common/http';
import { Component, computed, inject, LOCALE_ID, model } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ReportsClient, StoreDto, TenantReportDto } from '@core/api/api-client';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { SUPPRESS_ERROR_TOAST } from '@core/interceptors/error/error.interceptor';
import { formatGrams } from '@shared/pipes/gram.pipe';
import {
  ChartCard,
  ChartCardConfig,
  PageHeader,
  SummaryCard,
  SummaryCardData,
} from '@shared/ui';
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
  private readonly api = inject(ReportsClient);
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
      this.api.getTenantReport(params.storeId, new HttpContext().set(SUPPRESS_ERROR_TOAST, true)),
  });

  // Computed report data
  report = computed(() => this.reportResource.value());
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
        iconColor: 'amber',
      },
      {
        title: this.t('reports.totalPureGold'),
        value: r.totalPureGoldGrams,
        valueKind: 'weight',
        subtitle: this.t('reports.grossWeightSubtitle', {
          value: this.grams(r.totalGrossGoldGrams),
        }),
        icon: 'pi-chart-bar',
        iconColor: 'emerald',
      },
      {
        title: this.t('reports.totalPureSilver'),
        value: r.totalPureSilverGrams,
        valueKind: 'weight',
        subtitle: this.t('reports.grossWeightSubtitle', {
          value: this.grams(r.totalGrossSilverGrams),
        }),
        icon: 'pi-chart-bar',
        iconColor: 'sky',
      },
      {
        title: this.t('reports.totalFixedCost'),
        value: r.totalFixedCostProducts,
        subtitle: this.t('reports.activeProducts'),
        icon: 'pi-tag',
        iconColor: 'violet',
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
      subtitle: this.t('reports.purityDistSubtitle'),
      data: r.goldPurityDistribution.map((p) => ({
        label: this.purityLabel(p.purity, 'gold'),
        value: p.productCount,
      })),
      type: 'doughnut',
      valueSuffix: this.t('common.pieces'),
    };
  });

  silverPurityChartConfig = computed<ChartCardConfig | null>(() => {
    const r = this.report();
    if (!r || r.silverPurityDistribution.length === 0) return null;

    return {
      title: this.t('reports.silverPurityDistribution'),
      subtitle: this.t('reports.purityDistSubtitle'),
      data: r.silverPurityDistribution.map((p) => ({
        label: this.purityLabel(p.purity, 'silver'),
        value: p.productCount,
      })),
      color: 'sky',
      type: 'doughnut',
      valueSuffix: this.t('common.pieces'),
    };
  });

  categoryChartConfig = computed<ChartCardConfig | null>(() => {
    const r = this.report();
    if (!r || r.categoryDistribution.length === 0) return null;

    return {
      title: this.t('reports.categoryDistribution'),
      subtitle: this.t('reports.purityDistSubtitle'),
      data: r.categoryDistribution.map((c) => ({
        label: c.categoryName,
        value: c.productCount,
      })),
      color: 'sky',
      type: 'bar',
      horizontal: true,
      valueSuffix: this.t('common.pieces'),
    };
  });

  storeChartConfig = computed<ChartCardConfig | null>(() => {
    const r = this.report();
    if (!r || r.storeDistribution.length === 0 || this.selectedStoreId() !== undefined) return null;

    return {
      title: this.t('reports.storeDistribution'),
      subtitle: this.t('reports.purityDistSubtitle'),
      data: r.storeDistribution.map((s) => ({
        label: s.storeName,
        value: s.productCount,
      })),
      color: 'violet',
      type: 'bar',
      horizontal: true,
      valueSuffix: this.t('common.pieces'),
    };
  });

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
