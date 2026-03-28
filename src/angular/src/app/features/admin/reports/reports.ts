import { CommonModule } from '@angular/common';
import { Component, computed, inject, model } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ReportsClient, StoreDto, TenantReportDto } from '@core/api/api-client';
import { LookupDataService } from '@core/data/lookup-data.service';
import { injectT } from '@core/i18n';
import {
  ChartCard,
  ChartCardConfig,
  PageHeaderComponent,
  SummaryCard,
  SummaryCardData,
} from '@shared/ui';
import { CardModule } from 'primeng/card';
import { SelectModule } from 'primeng/select';
import { SkeletonModule } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { catchError } from 'rxjs';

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
    CommonModule,
    FormsModule,
    PageHeaderComponent,
    SummaryCard,
    ChartCard,
    CardModule,
    SelectModule,
    SkeletonModule,
    TableModule,
  ],
  templateUrl: './reports.html',
})
export class Reports {
  private readonly api = inject(ReportsClient);
  private readonly lookupData = inject(LookupDataService);
  protected readonly t = injectT();

  // ============================================================
  // State
  // ============================================================

  selectedStoreId = model<number | undefined>(undefined);
  stores = this.lookupData.stores;

  // Store options for dropdown (all stores + individual stores)
  storeOptions = computed<Array<{ label: string; value: number | undefined }>>(() => [
    { label: this.t('reports.allStores'), value: undefined },
    ...this.stores().map((s: StoreDto) => ({ label: s.name, value: s.id })),
  ]);

  // ============================================================
  // Data Loading
  // ============================================================

  reportResource = rxResource<TenantReportDto, { storeId: number | undefined }>({
    params: () => ({ storeId: this.selectedStoreId() }),
    stream: ({ params }) =>
      this.api.getTenantReport(params.storeId).pipe(
        catchError((error) => {
          console.error('Failed to load report data:', error);
          throw error;
        }),
      ),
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
        value: Number.parseFloat(r.totalPureGoldGrams.toFixed(3)),
        subtitle: this.t('reports.inGrams'),
        icon: 'pi-chart-bar',
        iconColor: 'emerald',
      },
      {
        title: this.t('reports.totalPureSilver'),
        value: Number.parseFloat(r.totalPureSilverGrams.toFixed(3)),
        subtitle: this.t('reports.inGrams'),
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
        label: p.purityLabel,
        value: p.productCount,
      })),
      type: 'doughnut',
    };
  });

  silverPurityChartConfig = computed<ChartCardConfig | null>(() => {
    const r = this.report();
    if (!r || r.silverPurityDistribution.length === 0) return null;

    return {
      title: this.t('reports.silverPurityDistribution'),
      subtitle: this.t('reports.purityDistSubtitle'),
      data: r.silverPurityDistribution.map((p) => ({
        label: p.purityLabel,
        value: p.productCount,
      })),
      color: 'sky',
      type: 'doughnut',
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
    };
  });

  // ============================================================
  // Table Data (sorted alphabetically by default)
  // ============================================================

  goldPurityTableData = computed(() =>
    [...(this.report()?.goldPurityDistribution ?? [])].sort((a, b) => a.purity - b.purity),
  );

  silverPurityTableData = computed(() =>
    [...(this.report()?.silverPurityDistribution ?? [])].sort((a, b) => a.purity - b.purity),
  );

  goldPurityTotalProducts = computed(
    () => this.report()?.goldPurityDistribution.reduce((sum, p) => sum + p.productCount, 0) ?? 0,
  );

  silverPurityTotalProducts = computed(
    () => this.report()?.silverPurityDistribution.reduce((sum, p) => sum + p.productCount, 0) ?? 0,
  );

  categoryTableData = computed(() =>
    [...(this.report()?.categoryDistribution ?? [])].sort((a, b) =>
      a.categoryName.localeCompare(b.categoryName),
    ),
  );

  storeTableData = computed(() =>
    [...(this.report()?.storeDistribution ?? [])].sort((a, b) =>
      a.storeName.localeCompare(b.storeName),
    ),
  );

  // Show store tab only when viewing all stores
  showStoreTab = computed(() => this.selectedStoreId() === undefined);
}
