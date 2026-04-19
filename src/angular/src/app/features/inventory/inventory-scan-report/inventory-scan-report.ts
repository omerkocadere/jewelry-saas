import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, input, OnInit, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import {
  InventoryProductDto,
  InventoryScanProductType,
  InventoryStocksClient,
  InventoryStockSummaryDto,
  MetalType,
} from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { TableState, TableStateDirective } from '@core/ui';
import { ProductDetail } from '@features/products/product-detail/product-detail';
import { PageHeaderComponent, SummaryCard, SummaryCardData } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { DrawerModule } from 'primeng/drawer';
import { InputTextModule } from 'primeng/inputtext';
import { SelectModule } from 'primeng/select';
import { SkeletonModule } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { throwError } from 'rxjs';

type ReportCardData = SummaryCardData & { category?: InventoryScanProductType };

@Component({
  selector: 'app-inventory-scan-report',
  imports: [
    DatePipe,
    DecimalPipe,
    RouterLink,
    PageHeaderComponent,
    SummaryCard,
    ProductDetail,
    ButtonModule,
    DrawerModule,
    InputTextModule,
    ReactiveFormsModule,
    SelectModule,
    SkeletonModule,
    TableModule,
    TableStateDirective,
    TagModule,
    Card,
  ],
  providers: [TableState],
  templateUrl: './inventory-scan-report.html',
})
export class InventoryScanReport implements OnInit {
  private readonly api = inject(InventoryStocksClient);
  private readonly fb = inject(FormBuilder);
  protected readonly t = injectT();
  readonly productsTable = inject<TableState<InventoryProductDto>>(TableState);

  // Route param
  id = input.required<string>();

  // Active scan result type (Found / Missing / Surplus) — set by card clicks
  readonly activeScanType = signal<InventoryScanProductType>('Found');

  // Detail drawer state
  readonly selectedCode = signal<string | null>(null);
  readonly detailDrawerVisible = signal(false);

  // Metal type filter options (localized)
  readonly metalTypeOptions = computed(() => [
    { label: this.t('productForm.metalTypeGold'), value: 'Gold' satisfies MetalType },
    { label: this.t('productForm.metalTypeSilver'), value: 'Silver' satisfies MetalType },
  ]);

  // Filter form for TableState
  readonly filterForm = this.fb.group({
    categoryName: [null as string | null],
    metalType: [null as MetalType | null],
  });

  // Summary data loading
  private readonly resource = rxResource<InventoryStockSummaryDto | null, { id: string }>({
    params: () => ({ id: this.id() }),
    stream: ({ params }) => {
      const numId = Number(params.id);
      if (Number.isNaN(numId)) return throwError(() => new Error('Invalid report ID'));
      return this.api.getInventoryScanReport(numId);
    },
  });

  readonly report = computed(() => (this.resource.hasValue() ? this.resource.value() : undefined));
  readonly isLoading = computed(() => this.resource.isLoading());
  readonly hasError = computed(() => this.resource.error() !== undefined);

  // Summary cards — clickable cards (Found/Missing/Surplus) have category set
  readonly summaryCards = computed<ReportCardData[]>(() => {
    const r = this.report();
    if (!r) return [];

    return [
      {
        title: this.t('inventory.report.totalActive'),
        value: r.stockAtCount,
        icon: 'pi-box',
        iconColor: 'sky',
      },
      {
        title: this.t('inventory.report.totalScanned'),
        value: r.scannedCount,
        icon: 'pi-wifi',
        iconColor: 'amber',
      },
      {
        title: this.t('inventory.report.found'),
        value: r.foundCount,
        icon: 'pi-check-circle',
        iconColor: 'emerald',
        category: 'Found',
      },
      {
        title: this.t('inventory.report.missing'),
        value: r.missingCount,
        icon: 'pi-times-circle',
        iconColor: 'red',
        category: 'Missing',
      },
      {
        title: this.t('inventory.report.surplus'),
        value: r.surplusCount,
        icon: 'pi-question-circle',
        iconColor: 'orange',
        category: 'Surplus',
      },
      {
        title: this.t('inventory.report.matchPercent'),
        value: r.matchPercentage,
        subtitle: `${r.foundCount} / ${r.stockAtCount}`,
        inlineSubtitle: true,
        icon: 'pi-percentage',
        iconColor: 'violet',
      },
    ];
  });

  ngOnInit(): void {
    const numId = Number(this.id());

    this.productsTable
      .withFilter(this.filterForm, { searchFieldName: 'searchTerm' })
      .connectSource((f, args) =>
        this.api.getInventoryScanProducts(
          numId,
          this.activeScanType(),
          f.categoryName,
          f.metalType,
          ...args,
        ),
      );
  }

  selectCategory(category: InventoryScanProductType): void {
    this.activeScanType.set(category);
    this.productsTable.reset();
  }

  openDetail(shortCode: string | undefined): void {
    if (!shortCode) return;
    this.selectedCode.set(shortCode);
    this.detailDrawerVisible.set(true);
  }
}
