import { DatePipe, DecimalPipe, NgOptimizedImage } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import {
  Component,
  computed,
  DestroyRef,
  effect,
  inject,
  Injector,
  signal,
  viewChild,
} from '@angular/core';
import { rxResource, takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import {
  FormBuilder,
  FormControl,
  FormsModule,
  ReactiveFormsModule,
  Validators,
} from '@angular/forms';
import { RouterLink } from '@angular/router';
import {
  API_BASE_URL,
  MetalType,
  PricingMode,
  ProductsClient,
  ProductState,
  ProductSummaryDto,
  SubscriptionsClient,
  UsageInfoDto,
  UserSearchDto,
  UsersClient,
} from '@core/api/api-client';
import { LookupData } from '@core/data/lookup-data';
import { BarcodeScanner } from '@core/hardware';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, InfiniteScroll, TableState, TableStateDirective } from '@core/ui';
import { DateRangeBinding } from '@core/utils/date-range-binding';
import { createModalHistorySync, ModalHistorySync } from '@core/utils/modal-history.utils';
import { ProductDetail } from '@features/products/product-detail/product-detail';
import { ProductLabelDialog } from '@features/products/product-list/product-label-dialog/product-label-dialog';
import { ProductMoveDialog } from '@features/products/product-list/product-move-dialog/product-move-dialog';
import { ExchangeRateBar } from '@shared/components/exchange-rate-bar/exchange-rate-bar';
import { ExpandPanel } from '@shared/components/expand-panel/expand-panel';
import { TenantAutocomplete } from '@shared/components/tenant-autocomplete/tenant-autocomplete';
import { UserAutocomplete } from '@shared/components/user-autocomplete/user-autocomplete';
import { AppCurrencyPipe } from '@shared/pipes/app-currency.pipe';
import { FilterPanel, PageHeader } from '@shared/ui';
import { format } from 'date-fns';
import { ButtonModule } from 'primeng/button';
import { ButtonGroup } from 'primeng/buttongroup';
import { CardModule } from 'primeng/card';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { DatePickerModule } from 'primeng/datepicker';
import { DialogModule } from 'primeng/dialog';
import { FloatLabelModule } from 'primeng/floatlabel';
import { IconFieldModule } from 'primeng/iconfield';
import { InputIconModule } from 'primeng/inputicon';
import { InputNumberModule } from 'primeng/inputnumber';
import { InputTextModule } from 'primeng/inputtext';
import { MultiSelectModule } from 'primeng/multiselect';
import { SelectModule } from 'primeng/select';
import { SkeletonModule } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { ImageModule } from 'primeng/image';
import { ToolbarModule } from 'primeng/toolbar';
import { TooltipModule } from 'primeng/tooltip';
import { EMPTY, Observable, map, of } from 'rxjs';
import { ProductFormDialog } from '../product-form-dialog/product-form-dialog';
import {
  getProductStateLabel,
  getProductStateOptions,
  getProductStateSeverity,
} from './product-helpers';

const COLUMN_STORAGE_KEY = 'ks-product-cols';
const DEFAULT_COLUMN_KEYS: string[] = [
  'productName',
  'purity',
  'metalType',
  'state',
  'isPublic',
  'grossWeight',
  'netWeight',
  'fixedCost',
  'profitMargin',
  'price',
  'categoryName',
  'storeName',
  'soldAt',
  'soldByUserFullName',
  'soldPrice',
];
const CURRENCY_SUFFIX: Record<string, string> = { TRY: ' ₺', USD: ' $', EUR: ' €' };

@Component({
  selector: 'app-products-list',
  imports: [
    AppCurrencyPipe,
    DatePipe,
    DecimalPipe,
    NgOptimizedImage,
    ReactiveFormsModule,
    FormsModule,
    RouterLink,
    TableModule,
    ButtonModule,
    ButtonGroup,
    TagModule,
    DatePickerModule,
    MultiSelectModule,
    SelectModule,
    InputTextModule,
    InputNumberModule,
    IconFieldModule,
    InputIconModule,
    ConfirmDialogModule,
    DialogModule,
    FloatLabelModule,
    CardModule,
    ExchangeRateBar,
    ExpandPanel,
    PageHeader,
    ProductFormDialog,
    ProductDetail,
    ProductLabelDialog,
    ProductMoveDialog,
    TableStateDirective,
    InfiniteScroll,
    FilterPanel,
    TooltipModule,
    ImageModule,
    SkeletonModule,
    ToolbarModule,
    TenantAutocomplete,
    UserAutocomplete,
  ],
  providers: [TableState],
  templateUrl: './product-list.html',
})
export class ProductList {
  // ── Dependencies ─────────────────────────────────────────────
  private readonly fb = inject(FormBuilder);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(API_BASE_URL);
  private readonly productsClient = inject(ProductsClient);
  private readonly subscriptionsClient = inject(SubscriptionsClient);
  private readonly usersClient = inject(UsersClient);
  private readonly confirmationHelper = inject(ConfirmDialogHelper);
  readonly sessionStore = inject(SessionStore);
  readonly lookupService = inject(LookupData);
  readonly productsTable = inject(TableState<ProductSummaryDto>);
  protected readonly t = injectT();

  readonly filterForm = this.fb.group({
    productCode: [null, [Validators.maxLength(20)]],
    productName: [null as string | null, [Validators.maxLength(200)]],
    categoryId: [null as number | null],
    state: [null as ProductState | null],
    isPublic: [null as boolean | null],
    storeId: [null as number | null],
    tenantId: [null as number | null],
    pricingMode: [null as PricingMode | null],
    metalType: [null as MetalType | null],
    soldByUserIds: new FormControl<number[] | null>(null),
    soldAtRange: new FormControl<Date[] | null>(null),
    soldPriceMin: [null as number | null, [Validators.max(9999999.99)]],
    soldPriceMax: [null as number | null, [Validators.max(9999999.99)]],
    measurementValue: [null as number | null, [Validators.max(999.99)]],
    createdAtRange: new FormControl<Date[] | null>(null),
    lastModifiedAtRange: new FormControl<Date[] | null>(null),
    createdByUserIds: new FormControl<number[] | null>(null),
    lastModifiedByUserIds: new FormControl<number[] | null>(null),
  });

  // ── Date range pickers ────────────────────────────────────────
  readonly soldAtRange = new DateRangeBinding(this.filterForm.controls.soldAtRange);
  readonly createdAtRange = new DateRangeBinding(this.filterForm.controls.createdAtRange);
  readonly lastModifiedAtRange = new DateRangeBinding(this.filterForm.controls.lastModifiedAtRange);

  // Narrows the store dropdown to stores belonging to the selected tenant (SuperAdmin only).
  private readonly selectedTenantId = toSignal(this.filterForm.controls.tenantId.valueChanges, {
    initialValue: null,
  });
  readonly filteredStores = computed(() => {
    const stores = this.lookupService.stores();
    const tenantId = this.selectedTenantId();
    if (!tenantId) return stores;
    return stores.filter((s) => s.tenantId === tenantId);
  });

  // SuperAdmin: fetches users for the selected tenant on demand.
  // Non-SuperAdmin: this resource stays idle; lookupService.users() is used instead.
  private readonly tenantUsersResource = rxResource<UserSearchDto[], number | null>({
    params: () => (this.sessionStore.isSuperAdmin() ? this.selectedTenantId() : null),
    stream: ({ params: tenantId }) => {
      if (tenantId === null) return of<UserSearchDto[]>([]);
      return this.usersClient
        .getUsersByTenant(tenantId)
        .pipe(map((users) => users.map((u) => ({ id: u.id, fullName: u.fullName }))));
    },
  });

  readonly tenantUsers = computed<UserSearchDto[]>(() => {
    if (!this.sessionStore.isSuperAdmin()) {
      return this.lookupService.users();
    }
    return this.tenantUsersResource.hasValue() ? (this.tenantUsersResource.value() ?? []) : [];
  });

  // Show multi-select when the user list is known up front:
  //   • Non-SuperAdmin always has it (from lookupService).
  //   • SuperAdmin only gets it after selecting a tenant (fetched dynamically).
  //   SuperAdmin without a tenant sees user-autocomplete for global search.
  readonly showUserMultiSelect = computed(
    () => !this.sessionStore.isSuperAdmin() || this.selectedTenantId() !== null,
  );

  // ── Table & selection ────────────────────────────────────────
  // ID-based selection: survives filter/page changes because the set of selected IDs
  // is preserved across reloads. productsTable.selection recomputes the matched T[]
  // from the current page on every items() change.
  // withSelection() is called in the constructor after connectSource().
  readonly selectedProducts = this.productsTable.selection;
  readonly selectedProductIds = computed(() => this.selectedProducts().map((p) => p.id));

  // True when selected products come from more than one store.
  // Used as a UX guard on the move dialog — mixing source stores in a single move can be confusing,
  // even though the backend technically supports it for TenantAdmin.
  readonly hasMixedStores = computed(() =>
    new Set(this.selectedProducts().map((p) => p.storeId)).size > 1,
  );

  // True when StockOfficer has selected at least one product not belonging to their assigned store.
  // StockOfficer is scoped to a single store; the backend enforces this and returns 403 StoreForbidden.
  // This signal blocks label and move operations early on the frontend to give clear feedback.
  readonly hasUnauthorizedStoreProducts = computed(() => {
    if (!this.sessionStore.isStockOfficer()) return false;
    const storeId = this.sessionStore.storeId();
    return this.selectedProducts().some((p) => p.storeId !== storeId);
  });

  // Decorates a raw DTO with derived UI-only fields (translated state label/severity).
  // Shared by both table (page-at-a-time) and grid (accumulated, infinite-scroll) views.
  private readonly decorate = (p: ProductSummaryDto) => ({
    ...p,
    stateLabel: getProductStateLabel(this.t, p.state),
    stateSeverity: getProductStateSeverity(p.state),
  });

  readonly displayItems = computed(() => this.productsTable.items().map(this.decorate));
  readonly gridItems = computed(() => this.productsTable.accumulatedItems().map(this.decorate));

  protected readonly skeletonItems = Array.from({ length: 10 });

  // ── Export ────────────────────────────────────────────────────
  // Factory (not a computed): the timestamp must reflect the moment the user clicks export,
  // not first render. A signal-less `computed` would evaluate once and cache forever, so a
  // tab left open for hours would download with a stale page-load timestamp. FilterPanel
  // resolves this at click time.
  readonly exportFileName = (): string =>
    `${this.t('export.filePrefix.products')}-${format(new Date(), 'yyyy-MM-dd_HH-mm')}.xlsx`;

  readonly exportFn = (): Observable<Blob> =>
    this.http.get(`${this.baseUrl}/api/Products/export`, {
      params: this.buildExportParams(),
      responseType: 'blob',
      withCredentials: true,
    });

  private buildExportParams(): Record<string, string | string[]> {
    const f = this.filterForm.getRawValue();
    const params: Record<string, string | string[]> = {};

    if (f.productCode) params['productCode'] = f.productCode;
    if (f.productName) params['productName'] = f.productName;
    if (f.categoryId != null) params['categoryId'] = String(f.categoryId);
    if (f.state) params['state'] = f.state;
    if (f.isPublic != null) params['isPublic'] = String(f.isPublic);
    if (f.storeId != null) params['storeId'] = String(f.storeId);
    if (f.tenantId != null) params['tenantId'] = String(f.tenantId);
    if (f.pricingMode) params['pricingMode'] = f.pricingMode;
    if (f.metalType) params['metalType'] = f.metalType;

    DateRangeBinding.applyToParams(params, f.soldAtRange, 'soldAfter', 'soldBefore');
    if (f.soldByUserIds?.length) params['soldByUserIds'] = f.soldByUserIds.map(String);
    if (f.soldPriceMin != null) params['soldPriceMin'] = String(f.soldPriceMin);
    if (f.soldPriceMax != null) params['soldPriceMax'] = String(f.soldPriceMax);
    if (f.measurementValue != null) params['measurementValue'] = String(f.measurementValue);

    DateRangeBinding.applyToParams(params, f.createdAtRange, 'createdAfter', 'createdBefore');
    if (f.createdByUserIds?.length) params['createdByUserIds'] = f.createdByUserIds.map(String);

    DateRangeBinding.applyToParams(
      params,
      f.lastModifiedAtRange,
      'lastModifiedAfter',
      'lastModifiedBefore',
    );
    if (f.lastModifiedByUserIds?.length)
      params['lastModifiedByUserIds'] = f.lastModifiedByUserIds.map(String);

    return params;
  }

  // ── Select options ────────────────────────────────────────────
  readonly stateOptions = computed(() => getProductStateOptions(this.t));
  readonly publicOptions = computed(() => [
    { label: this.t('productList.public'), value: true },
    { label: this.t('productList.private'), value: false },
  ]);
  readonly pricingModeOptions = computed<{ label: string; value: PricingMode }[]>(() => [
    { label: this.t('productForm.pricingModeGramBased'), value: 'GramBased' },
    { label: this.t('productForm.pricingModeFixedCost'), value: 'FixedCost' },
  ]);
  readonly metalTypeOptions = computed<{ label: string; value: MetalType }[]>(() => [
    { label: this.t('productForm.metalTypeGold'), value: 'Gold' },
    { label: this.t('productForm.metalTypeSilver'), value: 'Silver' },
  ]);

  // ── Layout helpers ────────────────────────────────────────────
  readonly viewMode = signal<'table' | 'grid'>('table');

  // Switches table/grid view. Grid uses a larger page size (24 vs 10) since it loads
  // via infinite-scroll accumulation rather than per-page paginator clicks — fewer,
  // larger fetches reduce round-trips while scrolling. Both reload() to start clean
  // at page 1 so accumulatedItems() doesn't carry over stale pages from the other view.
  protected setView(mode: 'table' | 'grid'): void {
    if (this.viewMode() === mode) return;
    this.viewMode.set(mode);
    this.productsTable.withPageSize(mode === 'grid' ? 24 : 10).reload();
  }

  readonly hasNoStores = computed(
    () => !this.lookupService.storesLoading() && this.lookupService.stores().length === 0,
  );

  private readonly preferredCurrency = computed(() => this.lookupService.preferredCurrency());
  readonly soldPriceSuffix = computed(() => CURRENCY_SUFFIX[this.preferredCurrency() ?? ''] ?? '');

  // With xl:grid-cols-5: non-SA has 12 inputs → col-span-3 (12+3=15=3×5); SA has 13 → col-span-2 (13+2=15=3×5).
  // With md:grid-cols-4: non-SA 12 → 3 full rows → col-span-4; SA 13 → 1 leftover → col-span-3.
  readonly actionsColSpanClass = computed(() =>
    this.sessionStore.isSuperAdmin()
      ? 'sm:col-span-2 md:col-span-4 xl:col-span-3'
      : 'sm:col-span-2 md:col-span-4 xl:col-span-4',
  );

  // ── Column visibility toggle ──────────────────────────────────
  readonly selectedColumnKeys = signal<string[]>(this.loadColumnKeys());
  private readonly visibleColumnSet = computed(() => new Set(this.selectedColumnKeys()));

  readonly columnOptions = computed(() => [
    { key: 'productName', label: this.t('productList.columnProductName') },
    { key: 'purity', label: this.t('productList.columnPurity') },
    { key: 'metalType', label: this.t('productList.columnMetalType') },
    { key: 'state', label: this.t('productList.columnStatus') },
    { key: 'isPublic', label: this.t('productList.columnVisibility') },
    { key: 'grossWeight', label: this.t('productList.columnWeight') },
    { key: 'netWeight', label: this.t('productList.columnNetWeight') },
    { key: 'measurementValue', label: this.t('productList.columnMeasurementValue') },
    { key: 'fixedCost', label: this.t('productList.columnFixedCost') },
    { key: 'profitMargin', label: this.t('productList.columnProfitMargin') },
    { key: 'price', label: this.t('productList.columnPrice') },
    { key: 'categoryName', label: this.t('productList.columnCategory') },
    { key: 'storeName', label: this.t('productList.columnStore') },
    { key: 'soldAt', label: this.t('productList.columnSoldAt') },
    { key: 'soldByUserFullName', label: this.t('productList.columnSoldBy') },
    { key: 'soldPrice', label: this.t('productList.columnSoldPrice') },
    { key: 'created', label: this.t('productList.columnCreated') },
    { key: 'createdBy', label: this.t('productList.columnCreatedBy') },
    { key: 'lastModified', label: this.t('productList.columnLastModified') },
    { key: 'lastModifiedBy', label: this.t('productList.columnLastModifiedBy') },
    ...(this.sessionStore.isSuperAdmin()
      ? [{ key: 'tenantName', label: this.t('productList.columnTenant') }]
      : []),
  ]);

  // Fixed columns that cannot be hidden: checkbox + image + code + actions
  private readonly fixedColumnCount = 4;

  readonly tableColspan = computed(() => {
    const visible = this.visibleColumnSet();
    return this.fixedColumnCount + this.columnOptions().filter((c) => visible.has(c.key)).length;
  });

  isColVisible(key: string): boolean {
    return this.visibleColumnSet().has(key);
  }

  onColumnSelectionChange(keys: string[]): void {
    this.selectedColumnKeys.set(keys);
    try {
      localStorage.setItem(COLUMN_STORAGE_KEY, JSON.stringify(keys));
    } catch {
      /* storage not available */
    }
  }

  private loadColumnKeys(): string[] {
    try {
      const saved = localStorage.getItem(COLUMN_STORAGE_KEY);
      const parsed: unknown = saved ? JSON.parse(saved) : null;
      if (Array.isArray(parsed) && parsed.length > 0) return parsed as string[];
    } catch {
      /* ignore */
    }
    return [...DEFAULT_COLUMN_KEYS];
  }

  // ── Subscription usage ────────────────────────────────────────
  protected readonly usageResource = rxResource<UsageInfoDto, boolean>({
    params: () => this.sessionStore.isTenantAdmin(),
    stream: ({ params: isTenantAdmin }) => {
      if (!isTenantAdmin) return EMPTY;
      return this.subscriptionsClient.getUsage(0);
    },
  });
  readonly productUsage = computed(() =>
    this.usageResource.hasValue() ? this.usageResource.value() : undefined,
  );

  // ── Dialog & drawer state ─────────────────────────────────────
  readonly dialogVisible = signal(false);
  readonly selectedProductId = signal<number | null>(null);
  readonly showLabelDialog = signal(false);
  readonly showMoveDialog = signal(false);
  readonly detailDrawerVisible = signal(false);
  readonly selectedProductShortCode = signal<string | null>(null);
  private readonly productDetailComponent = viewChild(ProductDetail);
  private readonly detailModalHistorySync: ModalHistorySync;

  // ── Lifecycle ─────────────────────────────────────────────────
  constructor() {
    this.detailModalHistorySync = createModalHistorySync({
      destroyRef: this.destroyRef,
      injector: this.injector,
      modalState: 'productDetail',
      isVisible: this.detailDrawerVisible,
      close: () => this.detailDrawerVisible.set(false),
    });

    const barcodeScanner = inject(BarcodeScanner);
    barcodeScanner
      .scans$()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((code) => {
        // Move dialog subscribes to BarcodeScanner directly — don't also open product detail.
        if (this.showMoveDialog()) return;
        this.openDetailByShortCode(code);
      });

    // Pause the scanner for dialogs that have keyboard-input but should NOT handle scan events.
    // The move dialog is excluded: it subscribes to BarcodeScanner itself for silent scanning.
    effect((onCleanup) => {
      if (this.dialogVisible() || this.showLabelDialog()) {
        barcodeScanner.pause();
        onCleanup(() => barcodeScanner.resume());
      }
    });

    // MetalType is only meaningful for GramBased products.
    // Disable the control to prevent user interaction when not applicable,
    // and reset its value to null whenever the user moves away from GramBased.
    // Note: TableState uses getRawValue() which includes disabled controls,
    // but the null value is stripped by removeNulls() so no metalType filter reaches the API.
    const metalCtrl = this.filterForm.controls.metalType;
    if (this.filterForm.controls.pricingMode.value !== 'GramBased') {
      metalCtrl.disable({ emitEvent: false });
    }

    this.filterForm.controls.tenantId.valueChanges
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => {
        this.filterForm.controls.storeId.setValue(null, { emitEvent: false });
        this.filterForm.controls.soldByUserIds.setValue(null, { emitEvent: false });
        // Reset single-value autocomplete controls too so the displayed selection clears.
        this.soldByUserIdCtrl.setValue(null, { emitEvent: false });
        this.createdByUserIdCtrl.setValue(null, { emitEvent: false });
        this.lastModifiedByUserIdCtrl.setValue(null, { emitEvent: false });
      });

    // Bridge single-value autocomplete controls to the array form controls.
    // Each emits to the array control so TableState picks up the change.
    this.createdByUserIdCtrl.valueChanges
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((id) => this.filterForm.controls.createdByUserIds.setValue(id ? [id] : null));

    this.lastModifiedByUserIdCtrl.valueChanges
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((id) =>
        this.filterForm.controls.lastModifiedByUserIds.setValue(id ? [id] : null),
      );

    this.soldByUserIdCtrl.valueChanges
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((id) => this.filterForm.controls.soldByUserIds.setValue(id ? [id] : null));

    this.filterForm.controls.pricingMode.valueChanges
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((mode) => {
        if (mode === 'GramBased') {
          metalCtrl.enable({ emitEvent: false });
        } else {
          metalCtrl.setValue(null, { emitEvent: false });
          metalCtrl.disable({ emitEvent: false });
        }
      });

    // Auto-init storeId filter for store-scoped roles (StoreStaff / StockOfficer)
    const userStoreId = this.sessionStore.storeId();
    if (userStoreId !== null) {
      this.filterForm.controls.storeId.setValue(userStoreId, { emitEvent: false });
    }

    // withSelection() tracks selection by product ID so checked rows survive
    // filter changes and page navigation — the ID set is preserved across reloads.
    // (Called explicitly below so intent is visible even though the default id selector
    // already keys on `.id`.)
    this.productsTable
      .withFilter(this.filterForm)
      .connectSource((f, args) => {
        const sold = DateRangeBinding.formatPair(f.soldAtRange);
        const created = DateRangeBinding.formatPair(f.createdAtRange);
        const lm = DateRangeBinding.formatPair(f.lastModifiedAtRange);

        return this.productsClient.getProducts(
          f.productCode,
          f.productName,
          f.categoryId,
          f.state,
          f.isPublic,
          f.storeId,
          f.tenantId,
          f.pricingMode,
          f.metalType,
          f.soldByUserIds,
          sold?.after,
          sold?.before,
          f.soldPriceMin,
          f.soldPriceMax,
          f.measurementValue,
          created?.after,
          created?.before,
          f.createdByUserIds,
          lm?.after,
          lm?.before,
          f.lastModifiedByUserIds,
          ...args,
        );
      })
      .withSelection();
  }

  canEditProduct(product: ProductSummaryDto): boolean {
    return this.sessionStore.canEditProduct(product.storeId);
  }

  // ── Product form (create / edit) ───────────────────────────────
  openCreateDialog() {
    this.selectedProductId.set(null);
    this.dialogVisible.set(true);
  }

  openEditDialog(id: number) {
    this.selectedProductId.set(id);
    this.dialogVisible.set(true);
  }

  onProductSaved() {
    this.productsTable.reload();
    // If product detail modal is open, reload it to show updated data.
    this.productDetailComponent()?.reloadProduct();
  }

  onDetailProductSaved() {
    // Detail component already reloaded its own resource before emitting.
    // Only the table needs a refresh here — calling reloadProduct() again
    // would trigger a redundant second HTTP request.
    this.productsTable.reload();
  }

  // ── Delete & bulk actions ─────────────────────────────────────
  confirmDelete(product: ProductSummaryDto) {
    this.confirmationHelper.confirmDelete(() => this.productsClient.deleteProduct(product.id), {
      message: this.t('productList.confirmDelete', { code: product.code }),
      onSuccess: () => this.productsTable.reload(),
    });
  }

  bulkDelete(): void {
    const selected = this.selectedProducts();
    if (selected.length === 0) return;

    this.confirmationHelper.confirmDelete(
      () => this.productsClient.bulkSoftDeleteProducts({ productIds: selected.map((p) => p.id) }),
      {
        header: this.t('productList.bulkDeleteHeader'),
        message: this.t('productList.bulkDeleteConfirm', { count: selected.length }),
        successMessage: this.t('productList.bulkDeleteSuccess', { count: selected.length }),
        onSuccess: () => {
          this.productsTable.clearSelection();
          this.productsTable.reload();
        },
      },
    );
  }

  onProductsMoved(): void {
    this.productsTable.clearSelection();
  }

  // ── Detail drawer ─────────────────────────────────────────────
  openDetailByShortCode(shortCode: string | null | undefined) {
    if (!shortCode) return;
    const sameCode = this.selectedProductShortCode() === shortCode;
    this.selectedProductShortCode.set(shortCode);
    if (!this.detailDrawerVisible()) {
      this.detailDrawerVisible.set(true);
      this.detailModalHistorySync.pushEntry();
    }
    if (sameCode) this.productDetailComponent()?.reloadProduct();
  }

  // ── User autocomplete controls (SuperAdmin: single-user select when no tenant chosen) ───
  // Separate FormControl<number|null> instances are needed because [formControl] is the only
  // reliable way to connect a CVA inside a [formGroup] — ngModel doesn't register onChange
  // properly in that context.
  readonly createdByUserIdCtrl = new FormControl<number | null>(null);
  readonly lastModifiedByUserIdCtrl = new FormControl<number | null>(null);
  readonly soldByUserIdCtrl = new FormControl<number | null>(null);
}
