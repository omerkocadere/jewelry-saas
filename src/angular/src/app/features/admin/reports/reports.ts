import { CommonModule } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Client, StoreDto, TenantReportDto } from '@core/api/api-client';
import { LookupDataService } from '@core/data/lookup-data.service';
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
  private readonly api = inject(Client);
  private readonly lookupData = inject(LookupDataService);

  // ============================================================
  // State
  // ============================================================

  selectedStoreId = signal<number | undefined>(undefined);
  stores = this.lookupData.stores;

  // Store options for dropdown (all stores + individual stores)
  storeOptions = computed<Array<{ label: string; value: number | undefined }>>(() => [
    { label: 'Tüm Mağazalar', value: undefined },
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
        title: 'Toplam Ürün',
        value: r.totalProducts,
        subtitle: 'Aktif ürün sayısı',
        icon: 'pi-box',
        iconColor: 'amber',
      },
      {
        title: 'Toplam Has Altın',
        value: Number.parseFloat(r.totalPureGoldGrams.toFixed(2)),
        subtitle: 'Gram cinsinden',
        icon: 'pi-chart-bar',
        iconColor: 'emerald',
      },
    ];
  });

  // ============================================================
  // Chart Configurations
  // ============================================================

  purityChartConfig = computed<ChartCardConfig | null>(() => {
    const r = this.report();
    if (!r || r.purityDistribution.length === 0) return null;

    return {
      title: 'Ayar Dağılımı',
      subtitle: 'Ürün adedi bazında',
      data: r.purityDistribution.map((p) => ({
        label: p.purityLabel,
        value: p.productCount,
      })),
      type: 'doughnut',
    };
  });

  categoryChartConfig = computed<ChartCardConfig | null>(() => {
    const r = this.report();
    if (!r || r.categoryDistribution.length === 0) return null;

    return {
      title: 'Kategori Dağılımı',
      subtitle: 'Ürün adedi bazında',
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
      title: 'Mağaza Dağılımı',
      subtitle: 'Ürün adedi bazında',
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

  purityTableData = computed(() =>
    [...(this.report()?.purityDistribution ?? [])].sort((a, b) => a.purity - b.purity),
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

  // ============================================================
  // Table Totals
  // ============================================================

  purityTotalProductCount = computed(() =>
    this.purityTableData().reduce((sum, item) => sum + item.productCount, 0),
  );

  purityTotalPureGoldGrams = computed(() =>
    this.purityTableData().reduce((sum, item) => sum + item.pureGoldGrams, 0),
  );

  categoryTotalProductCount = computed(() =>
    this.categoryTableData().reduce((sum, item) => sum + item.productCount, 0),
  );

  categoryTotalPureGoldGrams = computed(() =>
    this.categoryTableData().reduce((sum, item) => sum + item.pureGoldGrams, 0),
  );

  storeTotalProductCount = computed(() =>
    this.storeTableData().reduce((sum, item) => sum + item.productCount, 0),
  );

  storeTotalPureGoldGrams = computed(() =>
    this.storeTableData().reduce((sum, item) => sum + item.pureGoldGrams, 0),
  );

  // Show store tab only when viewing all stores
  showStoreTab = computed(() => this.selectedStoreId() === undefined);
}
