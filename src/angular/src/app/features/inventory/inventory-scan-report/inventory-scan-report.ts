import { DatePipe } from '@angular/common';
import {
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  input,
  linkedSignal,
  numberAttribute,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import { Router } from '@angular/router';
import { InventoryStocksService } from '@core/api/inventory-stocks/inventory-stocks.service';
import { InventoryScanProductType } from '@core/api/models';
import type {
  CategoryBreakdownDto,
  GetInventoryScanProductsParams,
  InventoryProductDto,
  InventoryStockReportDto,
  MetalType,
  ProductState,
  PurityBreakdownDto,
  QrScanLiveDto,
} from '@core/api/models';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, TableState, TableStateDirective, ViewportFit } from '@core/ui';
import { ProductDetail } from '@features/products/product-detail/product-detail';
import { SIGNAL_FORM } from '@shared/forms';
import { GramPipe } from '@shared/money';
import { EmptyState, FilterPanel, PageHeader, UserName } from '@shared/ui';
import {
  getKaratLabel,
  getMetalTypeOptions,
  getProductStateLabel,
  getProductStateOptions,
  getProductStateSeverity,
} from '@shared/utils/product-helpers';
import { AvatarModule } from 'primeng/avatar';
import { AvatarGroupModule } from 'primeng/avatargroup';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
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
import { applyParticipantJoined, applyQrScanItem, openQrScanStream } from '../inventory-sse.utils';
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
    GramPipe,
    EmptyState,
    PageHeader,
    InventorySummaryCard,
    ProductDetail,
    AvatarModule,
    AvatarGroupModule,
    ButtonDirective,
    PopoverModule,
    InputTextModule,
    MessageModule,
    SIGNAL_FORM,
    SelectModule,
    SkeletonModule,
    TableModule,
    TableStateDirective,
    TagModule,
    Card,
    FilterPanel,
    ProgressBarModule,
    TabsModule,
    UserName,
    ViewportFit,
  ],
  providers: [TableState],
  templateUrl: './inventory-scan-report.html',
  host: { class: 'block' },
})
export class InventoryScanReport {
  /** The end of what the page draws: the table is fitted to the screen up to here ({@link ViewportFit}). */
  protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

  private readonly api = inject(InventoryStocksService);
  private readonly router = inject(Router);
  protected readonly session = inject(SessionStore);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly lookupData = inject(LookupData);
  protected readonly t = injectT();
  readonly productsTable = inject(TableState<InventoryProductDto>);

  // Live state — populated via SSE while the scan is Open (same pattern as qr-scan.ts).
  //
  // One scan's, so it is linked to the scan on screen: the router reuses this component when only
  // the id changes, and the count of the report before would otherwise stand over the next one.
  protected readonly liveData = linkedSignal({
    source: () => this.scanId(),
    computation: (): QrScanLiveDto | null => null,
  });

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
  /** From the route. `numberAttribute` because a route param arrives as a string. */
  id = input.required({ transform: numberAttribute });

  // Active scan result type (Found / Missing / Surplus) — set by card clicks and the tab strip
  private static readonly SCAN_TYPES = Object.values(InventoryScanProductType);
  readonly activeScanType = signal<InventoryScanProductType>('Found');

  // Detail drawer state
  readonly selectedProductId = signal<number | null>(null);
  readonly detailDrawerVisible = signal(false);

  // True if current user can finalize/cancel this scan (TenantAdmin or the creator)
  readonly canManage = computed(() => {
    const r = this.report();
    if (!r) return false;
    return this.session.isTenantAdmin() || this.session.user()?.id === r.createdBy;
  });

  // Metal type filter options (localized)
  readonly metalTypeOptions = computed(() => getMetalTypeOptions(this.t));

  // Product-state filter options (only meaningful for Surplus rows)
  readonly stateOptions = computed(() => getProductStateOptions(this.t));

  // True when the active scan-result tab is 'Surplus' — toggles current store/state UI.
  readonly isSurplusView = computed(() => this.activeScanType() === 'Surplus');

  // Each tab runs out of rows for its own reason, so each gets its own sentence. The key is built
  // here rather than switched in the template: the four cases are one fact about the active tab.
  readonly emptyKey = computed(() => `inventory.report.empty${this.activeScanType()}`);

  // A factory, not a constant: `clear` hands the result straight to the model, so a shared object
  // would let one screen's cleared values alias the next one's.
  private static defaults() {
    return {
      // `''`, not `null`: a native text input reading a null model value parses its own text as a
      // number and rejects anything else (`getNativeControlValue`).
      categoryName: '',
      metalType: null as MetalType | null,
      storeId: null as number | null,
      state: null as ProductState | null,
    };
  }

  /** The model *is* the criteria — `connectSource` takes a plain Signal, so no bridge is needed. */
  private readonly criteria = signal(InventoryScanReport.defaults());
  protected readonly filterForm = form(this.criteria);

  /**
   * NaN when the URL segment is not an id at all — `/inventory/foo` matches the `:id` route, so this
   * has to be checked before anything is requested.
   */
  private readonly scanId = this.id;

  // Summary data loading. A bad id surfaces as an error (the template shows it); it is a broken
  // URL, not a "nothing to fetch yet" state. Toast suppressed: the page says the failure itself, and
  // without it a scan that is not there — or not this store's — would be reported twice.
  private readonly resource = rxResource({
    params: () => this.scanId(),
    stream: ({ params: id }) =>
      Number.isNaN(id)
        ? throwError(() => new Error('Invalid report ID'))
        : this.api.getInventoryScanReport(id, suppressErrors()),
  });

  readonly report = computed(() => (this.resource.hasValue() ? this.resource.value() : undefined));
  readonly isLoading = this.resource.isLoading;
  readonly hasError = computed(() => this.resource.error() !== undefined);

  /**
   * The scan whose live stream this screen follows, or null: only an open QR scan has one.
   *
   * <p>An id rather than the report, because a re-read hands back a new object for the same scan —
   * and that is not a reason to hang up and dial again.</p>
   */
  private readonly liveScanId = computed(() => {
    const report = this.report();

    return report?.status === 'Open' && report.scanType === 'QrCode' ? this.scanId() : null;
  });

  constructor() {
    // The stream follows the scan on screen: open while that is an open QR scan, and closed the
    // moment it is not — the scan finished, another report took this screen's place, or the screen
    // was left. `onCleanup` is all three, so no stream is held in a field for a second teardown to
    // keep in step with this one. A signal driving an imperative, non-signal API is the one thing
    // an effect is for; nothing here writes a signal while it runs.
    effect((onCleanup) => {
      const scanId = this.liveScanId();
      if (scanId === null) return;

      const stream = openQrScanStream(scanId, {
        initialState: (data) => this.liveData.set(data),
        scanItem: (item) => this.liveData.update((d) => applyQrScanItem(d, item)),
        participantJoined: (p) => this.liveData.update((d) => applyParticipantJoined(d, p)),
      });

      // The scan finished elsewhere: re-read the now-final report. A report that is no longer open
      // has no live scan, and that is what hangs up.
      stream.addEventListener('status-changed', () => this.resource.reload());

      onCleanup(() => stream.close());
    });

    this.productsTable.connectSource({
      criteria: this.criteria,
      // Only the filters reset; the active tab is navigation, not a filter.
      clear: () => this.criteria.set(InventoryScanReport.defaults()),
      // `id` and `activeScanType` are read here, so switching tab or deep-linking another scan
      // refetches on its own — no manual reload.
      params: (f, page): GetInventoryScanProductsParams | undefined => {
        // A broken URL used to reach the wire as `/api/InventoryStocks/NaN/products`.
        if (Number.isNaN(this.scanId())) return undefined;
        return {
          ...page,
          ProductType: this.activeScanType(),
          CategoryName: f.categoryName,
          MetalType: f.metalType,
          // Store and state only narrow the Surplus list; the other tabs ignore them.
          StoreId: this.isSurplusView() ? f.storeId : undefined,
          State: this.isSurplusView() ? f.state : undefined,
        };
      },
      fetch: (params) => this.api.getInventoryScanProducts(this.scanId(), params),
    });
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
      {
        title: this.t('inventory.report.totalActive'),
        icon: 'pi-box',
        iconColor: 'info',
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
        iconColor: 'success',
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
        iconColor: 'error',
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
        iconColor: 'warn',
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
        iconColor: 'neutral',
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
        iconColor: 'help',
        matchPercentage: r.matchPercentage,
        matchFoundCount: r.foundCount,
        matchTotalCount: r.stockAtCount,
        breakdowns: bds
          .filter((bd) => bd.stockAtCount > 0)
          .map((bd): PurityBreakdownEntry => ({
            metalType: bd.metalType,
            purity: bd.purity,
            count: 0,
            grossWeight: 0,
            matchPercentage: Math.min(
              100,
              Math.round((bd.foundCount / bd.stockAtCount) * 1000) / 10,
            ),
          })),
        categoryBreakdowns: cbds
          .filter((cb) => cb.stockAtCount > 0)
          .map((cb): CategoryBreakdownEntry => ({
            categoryName: cb.categoryName,
            count: 0,
            grossWeight: 0,
            matchPercentage: Math.min(
              100,
              Math.round((cb.foundCount / cb.stockAtCount) * 1000) / 10,
            ),
          })),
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

  /** `p-tabs` types its value `string | number | undefined`, so the tab click arrives untyped. Narrow
   * it against the generated enum instead of asserting — a value that isn't a scan type is ignored
   * rather than written into `activeScanType`, which `params` sends straight to the server. */
  protected onTabChange(value: string | number | undefined): void {
    const category = InventoryScanReport.SCAN_TYPES.find((t) => t === value);
    if (category) this.selectCategory(category);
  }

  selectCategory(category: InventoryScanProductType): void {
    // The tab is read inside `params`, so both the refetch and the return to page one follow from
    // this one write — TableState links `first` to the whole query, not to the filters alone.
    this.activeScanType.set(category);
    // Clear the Surplus-only filters on the way out so they don't come back when the user returns.
    // The table still fetches once: the request this produces is unchanged, because those two
    // fields are already dropped outside Surplus.
    if (category !== 'Surplus') {
      this.criteria.update((c) => ({ ...c, storeId: null, state: null }));
    }
  }

  openDetail(id: number): void {
    this.selectedProductId.set(id);
    this.detailDrawerVisible.set(true);
  }

  onJoin(): void {
    void this.router.navigate(['/inventory/qr-scan', this.id()]);
  }

  onCancelScan(): void {
    this.confirm.confirmCancel(() => this.api.cancelQrScan(this.scanId()), {
      header: this.t('inventory.scan.qr.confirmCancelTitle'),
      message: this.t('inventory.scan.qr.confirmCancelBody'),
      acceptLabel: this.t('inventory.scan.qr.cancelButton'),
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
