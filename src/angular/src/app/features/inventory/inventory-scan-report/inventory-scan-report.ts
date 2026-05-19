import { DatePipe, DecimalPipe, formatNumber } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID, OnInit, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import {
  InventoryProductDto,
  InventoryScanProductType,
  InventoryStocksClient,
  InventoryStockSummaryDto,
  MetalType,
  ProductState,
} from '@core/api/api-client';
import { LookupDataService } from '@core/data/lookup-data.service';
import { injectT } from '@core/i18n';
import { TableState, TableStateDirective } from '@core/ui';
import { ProductDetail } from '@features/products/product-detail/product-detail';
import {
  getProductStateLabel,
  getProductStateOptions,
  getProductStateSeverity,
} from '@features/products/product-list/product-helpers';
import { FilterPanel, PageHeaderComponent, SummaryCard, SummaryCardData } from '@shared/ui';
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
    FilterPanel,
  ],
  providers: [TableState],
  templateUrl: './inventory-scan-report.html',
})
export class InventoryScanReport implements OnInit {
  private readonly api = inject(InventoryStocksClient);
  private readonly fb = inject(FormBuilder);
  private readonly locale = inject(LOCALE_ID);
  protected readonly lookupData = inject(LookupDataService);
  protected readonly t = injectT();
  readonly productsTable = inject<TableState<InventoryProductDto>>(TableState);

  // Expose product-state helpers to the template (Surplus rows show live state).
  protected readonly stateLabel = getProductStateLabel;
  protected readonly stateSeverity = getProductStateSeverity;

  // Route param
  id = input.required<string>();

  // Active scan result type (Found / Missing / Surplus) — set by card clicks
  readonly activeScanType = signal<InventoryScanProductType>('Found');

  // Detail drawer state
  readonly selectedProductId = signal<number | null>(null);
  readonly detailDrawerVisible = signal(false);

  // Metal type filter options (localized)
  readonly metalTypeOptions = computed(() => [
    { label: this.t('productForm.metalTypeGold'), value: 'Gold' satisfies MetalType },
    { label: this.t('productForm.metalTypeSilver'), value: 'Silver' satisfies MetalType },
  ]);

  // Product-state filter options (only meaningful for Surplus rows)
  readonly stateOptions = computed(() => getProductStateOptions(this.t));

  // True when the active scan-result tab is 'Surplus' — toggles current store/state UI.
  readonly isSurplusView = computed(() => this.activeScanType() === 'Surplus');

  // True for Missing and Surplus — shows the live current-state column.
  readonly showStateColumn = computed(() => this.activeScanType() === 'Surplus');

  // Filter form for TableState
  readonly filterForm = this.fb.group({
    categoryName: [null as string | null],
    metalType: [null as MetalType | null],
    storeId: [null as number | null],
    state: [null as ProductState | null],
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
        title: this.t('inventory.report.tagsScanned'),
        value: r.tagsScanned,
        icon: 'pi-wifi',
        iconColor: 'amber',
      },
      {
        title: this.t('inventory.report.totalActive'),
        value: r.stockAtCount,
        subtitle: r.stockGrossWeightTotal
          ? `${formatNumber(r.stockGrossWeightTotal, this.locale, '1.2-2')} gr`
          : undefined,
        icon: 'pi-box',
        iconColor: 'sky',
      },

      // {
      //   title: this.t('inventory.report.unknownTags'),
      //   value: r.unknownTags,
      //   icon: 'pi-question-circle',
      //   iconColor: 'slate',
      // },
      {
        title: this.t('inventory.report.found'),
        value: r.foundCount,
        subtitle: r.foundGrossWeightTotal
          ? `${formatNumber(r.foundGrossWeightTotal, this.locale, '1.2-2')} gr`
          : undefined,
        icon: 'pi-check-circle',
        iconColor: 'emerald',
        category: 'Found',
      },
      {
        title: this.t('inventory.report.missing'),
        value: r.missingCount,
        subtitle: r.missingGrossWeightTotal
          ? `${formatNumber(r.missingGrossWeightTotal, this.locale, '1.2-2')} gr`
          : undefined,
        icon: 'pi-times-circle',
        iconColor: 'red',
        category: 'Missing',
      },
      {
        title: this.t('inventory.report.surplus'),
        value: r.surplusCount,
        subtitle: r.surplusGrossWeightTotal
          ? `${formatNumber(r.surplusGrossWeightTotal, this.locale, '1.2-2')} gr`
          : undefined,
        icon: 'pi-question-circle',
        iconColor: 'orange',
        category: 'Surplus',
      },
      {
        title: this.t('inventory.report.matchPercent'),
        value: r.matchPercentage,
        subtitle: `${r.foundCount} / ${r.stockAtCount}`,
        icon: 'pi-percentage',
        iconColor: 'violet',
      },
    ];
  });

  ngOnInit(): void {
    this.productsTable
      .withFilter(this.filterForm, { searchFieldName: 'searchTerm' })
      .connectSource((f, args) =>
        // `id` is a router-bound signal: read it inside the callback so the table
        // refetches automatically if the route param ever changes while this
        // component instance is reused.
        this.api.getInventoryScanProducts(
          Number(this.id()),
          this.activeScanType(),
          f.categoryName,
          f.metalType,
          this.isSurplusView() ? f.storeId : undefined,
          this.isSurplusView() ? f.state : undefined,
          ...args,
        ),
      );
  }

  selectCategory(category: InventoryScanProductType): void {
    this.activeScanType.set(category);
    // Clear store/state filters when leaving the Surplus tab so they don't leak
    // into Found/Missing queries on the next switch back.
    if (category !== 'Surplus') {
      this.filterForm.patchValue({ storeId: null, state: null }, { emitEvent: false });
    }
    this.productsTable.reload();
  }

  openDetail(id: number): void {
    this.selectedProductId.set(id);
    this.detailDrawerVisible.set(true);
  }
}
