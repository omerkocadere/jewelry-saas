import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, DestroyRef, effect, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import {
  API_BASE_URL,
  CategoryBreakdownDto,
  InventoryProductDto,
  InventoryScanProductType,
  InventoryStockReportDto,
  InventoryStocksClient,
  MetalType,
  ParticipantSummaryDto,
  ProductState,
  PurityBreakdownDto,
  QrScanItemDto,
  QrScanLiveDto,
} from '@core/api/api-client';
import { CoreContext } from '@core/context/core.context';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { TableState, TableStateDirective } from '@core/ui';
import { ProductDetail } from '@features/products/product-detail/product-detail';
import {
  getKaratLabel,
  getProductStateLabel,
  getProductStateOptions,
  getProductStateSeverity,
} from '@features/products/product-list/product-helpers';
import { FilterPanel, PageHeader } from '@shared/ui';
import { AvatarModule } from 'primeng/avatar';
import { AvatarGroupModule } from 'primeng/avatargroup';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { DrawerModule } from 'primeng/drawer';
import { InputTextModule } from 'primeng/inputtext';
import { MessageModule } from 'primeng/message';
import { PopoverModule } from 'primeng/popover';
import { ProgressBarModule } from 'primeng/progressbar';
import { SelectModule } from 'primeng/select';
import { SkeletonModule } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { TabsModule } from 'primeng/tabs';
import { TagModule } from 'primeng/tag';
import { throwError } from 'rxjs';
import { applyParticipantJoined, applyQrScanItem } from '../inventory-sse.utils';
import {
  CategoryBreakdownEntry,
  InventorySummaryCard,
  InventorySummaryCardData,
  PurityBreakdownEntry,
} from './inventory-summary-card/inventory-summary-card';

type ReportCardData = InventorySummaryCardData;

// Purity and category breakdown rows expose the same count/weight fields, so one pair of
// accessors feeds both — see the `bucket` helper in summaryCards.
type ScanBucket = PurityBreakdownDto | CategoryBreakdownDto;

@Component({
  selector: 'app-inventory-scan-report',
  imports: [
    DatePipe,
    DecimalPipe,
    RouterLink,
    PageHeader,
    InventorySummaryCard,
    ProductDetail,
    AvatarModule,
    AvatarGroupModule,
    ButtonModule,
    DrawerModule,
    PopoverModule,
    InputTextModule,
    MessageModule,
    ReactiveFormsModule,
    SelectModule,
    SkeletonModule,
    TableModule,
    TableStateDirective,
    TagModule,
    Card,
    FilterPanel,
    ProgressBarModule,
    TabsModule,
  ],
  providers: [TableState],
  templateUrl: './inventory-scan-report.html',
})
export class InventoryScanReport {
  private readonly api = inject(InventoryStocksClient);
  private readonly apiBaseUrl = inject(API_BASE_URL);
  private readonly fb = inject(FormBuilder);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly core = inject(CoreContext);
  protected readonly lookupData = inject(LookupData);
  protected readonly t = injectT();
  readonly productsTable = inject<TableState<InventoryProductDto>>(TableState);

  private eventSource: EventSource | null = null;

  // Live state — populated via SSE while the scan is Open (same pattern as qr-scan.ts)
  protected readonly liveData = signal<QrScanLiveDto | null>(null);

  // Expose product-state helpers to the template (Surplus rows show live state).
  protected readonly stateLabel = getProductStateLabel;
  protected readonly stateSeverity = getProductStateSeverity;
  protected readonly karatLabel = getKaratLabel;

  // Scope label for the report header: category and/or gold karat joined by ·, else "All Store".
  protected scopeText(r: InventoryStockReportDto): string {
    const parts = [r.categoryName, r.purity ? this.karatLabel(r.purity) : null].filter(
      (p): p is string => !!p,
    );
    return parts.length > 0 ? parts.join(' · ') : this.t('inventory.scope.allStore');
  }

  // Route param
  id = input.required<string>();

  // Active scan result type (Found / Missing / Surplus) — set by card clicks
  readonly activeScanType = signal<InventoryScanProductType>('Found');

  // Detail drawer state
  readonly selectedProductId = signal<number | null>(null);
  readonly detailDrawerVisible = signal(false);

  // True if current user can finalize/cancel this scan (TenantAdmin or the creator)
  readonly canManage = computed(() => {
    const r = this.report();
    if (!r) return false;
    return this.core.session.isTenantAdmin() || this.core.session.user()?.id === r.createdBy;
  });

  // Metal type filter options (localized)
  readonly metalTypeOptions = computed(() => [
    { label: this.t('productForm.metalTypeGold'), value: 'Gold' satisfies MetalType },
    { label: this.t('productForm.metalTypeSilver'), value: 'Silver' satisfies MetalType },
  ]);

  // Product-state filter options (only meaningful for Surplus rows)
  readonly stateOptions = computed(() => getProductStateOptions(this.t));

  // True when the active scan-result tab is 'Surplus' — toggles current store/state UI.
  readonly isSurplusView = computed(() => this.activeScanType() === 'Surplus');

  // Filter form for TableState
  readonly filterForm = this.fb.group({
    categoryName: [null as string | null],
    metalType: [null as MetalType | null],
    storeId: [null as number | null],
    state: [null as ProductState | null],
  });

  // Summary data loading
  private readonly resource = rxResource<InventoryStockReportDto | null, { id: string }>({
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

  constructor() {
    // Connect SSE once the report resolves as an Open QR scan (one-shot guard).
    effect(() => {
      const r = this.report();
      if (r?.status !== 'Open' || r?.scanType !== 'QrCode' || this.eventSource) return;
      this.connectSse(Number(this.id()));
    });

    this.destroyRef.onDestroy(() => {
      this.eventSource?.close();
      this.eventSource = null;
    });

    this.productsTable
      .withFilter(this.filterForm, { searchFieldName: 'searchTerm' })
      .connectSource((f, args) =>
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

  private connectSse(scanId: number): void {
    const es = new EventSource(`${this.apiBaseUrl}/api/InventoryStocks/qr/${scanId}/events`, {
      withCredentials: true,
    });

    es.addEventListener('initial-state', (e: MessageEvent) => {
      const data = JSON.parse(e.data) as QrScanLiveDto;
      this.liveData.set(data);
    });

    es.addEventListener('scan-item', (e: MessageEvent) => {
      const item = JSON.parse(e.data) as QrScanItemDto;
      this.liveData.update((d) => applyQrScanItem(d, item));
    });

    es.addEventListener('participant-joined', (e: MessageEvent) => {
      const participant = JSON.parse(e.data) as ParticipantSummaryDto;
      this.liveData.update((d) => applyParticipantJoined(d, participant));
    });

    es.addEventListener('status-changed', () => {
      es.close();
      this.eventSource = null;
      this.resource.reload();
    });

    es.onerror = () => {
      // EventSource auto-reconnects on transient errors — no manual action needed.
    };

    this.eventSource = es;
  }

  // Summary cards — clickable cards (Found/Missing/Surplus) have category set
  readonly summaryCards = computed<ReportCardData[]>(() => {
    const r = this.report();
    if (!r) return [];

    const bds: PurityBreakdownDto[] = r.purityBreakdowns ?? [];
    const cbds: CategoryBreakdownDto[] = r.categoryBreakdowns ?? [];

    // One bucket (Found, Missing, …) yields both the purity and category breakdown rows from
    // the same field accessors, since both DTOs share those count/weight fields.
    const bucket = (
      count: (m: ScanBucket) => number,
      weight: (m: ScanBucket) => number,
    ): Pick<ReportCardData, 'breakdowns' | 'categoryBreakdowns'> => ({
      breakdowns: bds.map((bd) => ({
        metalType: bd.metalType,
        purity: bd.purity,
        count: count(bd),
        grossWeight: weight(bd),
      })),
      categoryBreakdowns: cbds.map((cb) => ({
        categoryName: cb.categoryName,
        count: count(cb),
        grossWeight: weight(cb),
      })),
    });

    return [
      // "Okunan Tag" card — hidden per request. Uncomment to restore it as the first card.
      // {
      //   title: this.t('inventory.report.tagsScanned'),
      //   icon: 'pi-wifi',
      //   iconColor: 'amber',
      //   count: r.tagsScanned,
      //   grossWeight: bds.reduce((sum, bd) => sum + bd.tagsScannedGrossWeight, 0) || undefined,
      //   ...bucket(
      //     (m) => m.tagsScannedCount,
      //     (m) => m.tagsScannedGrossWeight,
      //   ),
      // },
      {
        title: this.t('inventory.report.totalActive'),
        icon: 'pi-box',
        iconColor: 'sky',
        count: r.stockAtCount,
        grossWeight: r.stockGrossWeightTotal || undefined,
        ...bucket(
          (m) => m.stockAtCount,
          (m) => m.stockGrossWeight,
        ),
      },
      {
        title: this.t('inventory.report.found'),
        icon: 'pi-check-circle',
        iconColor: 'emerald',
        category: 'Found',
        count: r.foundCount,
        grossWeight: r.foundGrossWeightTotal || undefined,
        ...bucket(
          (m) => m.foundCount,
          (m) => m.foundGrossWeight,
        ),
      },
      {
        title: this.t('inventory.report.missing'),
        icon: 'pi-times-circle',
        iconColor: 'red',
        category: 'Missing',
        count: r.missingCount,
        grossWeight: r.missingGrossWeightTotal || undefined,
        ...bucket(
          (m) => m.missingCount,
          (m) => m.missingGrossWeight,
        ),
      },
      {
        title: this.t('inventory.report.surplus'),
        icon: 'pi-question-circle',
        iconColor: 'orange',
        category: 'Surplus',
        count: r.surplusCount,
        grossWeight: r.surplusGrossWeightTotal || undefined,
        ...bucket(
          (m) => m.surplusCount,
          (m) => m.surplusGrossWeight,
        ),
      },
      {
        title: this.t('inventory.report.stateChanged'),
        icon: 'pi-arrow-right-arrow-left',
        iconColor: 'slate',
        category: 'StateChanged',
        count: r.stateChangedCount,
        grossWeight: r.stateChangedGrossWeightTotal || undefined,
        ...bucket(
          (m) => m.stateChangedCount,
          (m) => m.stateChangedGrossWeight,
        ),
      },
      {
        title: this.t('inventory.report.matchPercent'),
        icon: 'pi-percentage',
        iconColor: 'violet',
        matchPercentage: r.matchPercentage,
        matchFoundCount: r.foundCount,
        matchTotalCount: r.stockAtCount,
        breakdowns: bds
          .filter((bd) => bd.stockAtCount > 0)
          .map(
            (bd): PurityBreakdownEntry => ({
              metalType: bd.metalType,
              purity: bd.purity,
              count: 0,
              grossWeight: 0,
              matchPercentage: Math.min(
                100,
                Math.round((bd.foundCount / bd.stockAtCount) * 1000) / 10,
              ),
            }),
          ),
        categoryBreakdowns: cbds
          .filter((cb) => cb.stockAtCount > 0)
          .map(
            (cb): CategoryBreakdownEntry => ({
              categoryName: cb.categoryName,
              count: 0,
              grossWeight: 0,
              matchPercentage: Math.min(
                100,
                Math.round((cb.foundCount / cb.stockAtCount) * 1000) / 10,
              ),
            }),
          ),
      },
    ];
  });

  // Progress percentage for active QR scans (scannedUniqueProducts / totalProducts)
  readonly progressPercent = computed(() => {
    const r = this.report();
    if (!r) return 0;
    const scanned = this.liveData()?.scannedUniqueProducts ?? r.tagsScanned;
    const total = this.liveData()?.totalProducts ?? r.stockAtCount;
    if (!total) return 0;
    return Math.min(100, Math.round((scanned / total) * 100));
  });

  // Participants — live when SSE is active, fallback to resource data
  protected readonly participants = computed(
    () => this.liveData()?.participants ?? this.report()?.participants ?? [],
  );

  private readonly MAX_VISIBLE_AVATARS = 4;

  protected readonly participantAvatars = computed(() =>
    this.participants().slice(0, this.MAX_VISIBLE_AVATARS),
  );

  protected readonly hiddenParticipantsCount = computed(() =>
    Math.max(0, this.participants().length - this.MAX_VISIBLE_AVATARS),
  );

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

  onJoin(): void {
    this.router.navigate(['/inventory/qr-scan', this.id()]);
  }

  onCancelScan(): void {
    const numId = Number(this.id());
    this.core.confirm.confirmAction(() => this.api.cancelQrScan(numId), {
      header: this.t('inventory.scan.qr.confirmCancelTitle'),
      message: this.t('inventory.scan.qr.confirmCancelBody'),
      severity: 'error',
      acceptLabel: this.t('inventory.scan.qr.cancelButton'),
      acceptIcon: 'pi pi-times',
      acceptSeverity: 'danger',
      successMessage: this.t('inventory.scan.qr.cancelSuccess'),
      onSuccess: () => this.router.navigate(['/inventory']),
    });
  }

  protected getInitials(name: string | null | undefined): string {
    if (!name?.trim()) return '?';
    return name
      .trim()
      .split(/\s+/)
      .slice(0, 2)
      .map((part) => part.charAt(0).toUpperCase())
      .join('');
  }
}
