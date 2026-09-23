import { DatePipe } from '@angular/common';
import { Component, computed, inject, LOCALE_ID, signal, viewChild } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { form, max, maxLength, min } from '@angular/forms/signals';
import { RouterLink } from '@angular/router';
import type {
  ExportProductsParams,
  GetProductsParams,
  Karat,
  MetalType,
  PricingMode,
  ProductState,
  ProductSummaryDto,
} from '@core/api/models';
import { ProductsService } from '@core/api/products/products.service';
import { SubscriptionsService } from '@core/api/subscriptions/subscriptions.service';
import { MAX_MONEY_AMOUNT, PRODUCT_CODE_MAX_LENGTH } from '@core/constants';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { injectScanner } from '@core/scanning';
import { SessionStore } from '@core/state';
import {
  ConfirmDialogHelper,
  Criteria,
  InfiniteScroll,
  stripEmpty,
  TableState,
  TableStateDirective,
} from '@core/ui';
import { injectLocalStorage } from '@core/utils/local-storage';
import { BREAKPOINT, mediaQuerySignal } from '@core/utils/media-query.signal';
import { ProductDetail } from '@features/products/product-detail/product-detail';
import { ProductLabelDialog } from '@features/products/product-list/product-label-dialog/product-label-dialog';
import { TransferCreateDialog } from '@features/transfers/transfer-create-dialog/transfer-create-dialog';
import { SIGNAL_FORM } from '@shared/forms';
import { currencySymbol, FinePipe, GramPipe, SettlementPipe } from '@shared/money';
import {
  EmptyState,
  FilterPanel,
  ImagePreview,
  InfiniteScrollFooter,
  injectTenantUsers,
  PageHeader,
  TenantAutocomplete,
  timestampedFileName,
  UserFilter,
  UserName,
} from '@shared/ui';
import { completeRangeOnly, formatRange, type DateRange } from '@shared/utils/date-range';
import {
  getMetalTypeOptions,
  getPricingModeOptions,
  getProductStateLabel,
  getProductStateOptions,
  getProductStateSeverity,
  getProductStateStamp,
  getPurityFilterGroups,
  toKaratQueryValue,
} from '@shared/utils/product-helpers';
import { ButtonDirective } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { Checkbox } from 'primeng/checkbox';
import { DatePickerModule } from 'primeng/datepicker';
import { IconFieldModule } from 'primeng/iconfield';
import { InputIconModule } from 'primeng/inputicon';
import { InputNumberModule } from 'primeng/inputnumber';
import { InputTextModule } from 'primeng/inputtext';
import { SelectModule } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { SkeletonModule } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { ToolbarModule } from 'primeng/toolbar';
import { Tooltip } from 'primeng/tooltip';
import { Observable } from 'rxjs';
import { ProductFormDialog } from '../product-form-dialog/product-form-dialog';
import { ExchangeRateBar } from './exchange-rate-bar/exchange-rate-bar';
import { ExpandPanel } from './expand-panel/expand-panel';

const COLUMN_STORAGE_KEY = 'ks-product-cols';
const DEFAULT_COLUMN_KEYS: string[] = [
  'productName',
  'purity',
  'metalType',
  'state',
  'isPublic',
  'grossWeight',
  'netWeight',
  'cost',
  'profitMargin',
  'price',
  'categoryName',
  'storeName',
  'soldAt',
  'soldByUserFullName',
  'soldPrice',
];
/**
 * A factory, not a constant: `clear` hands the result straight to the model, so a shared object
 * would let one screen's cleared arrays alias the next one's. `storeId` is a parameter rather than
 * a `SessionStore` read so the filter shape stays a plain, nameable type — a store-scoped role
 * (StoreStaff / StockOfficer) starts, and clears back to, its own store.
 */
function defaultFilters(storeId: number | null) {
  return {
    productCode: '',
    productName: '',
    categoryId: null as number | null,
    state: null as ProductState | null,
    isPublic: null as boolean | null,
    storeId,
    tenantId: null as number | null,
    pricingMode: null as PricingMode | null,
    metalType: null as MetalType | null,
    purity: null as Karat | null,
    soldByUserIds: [] as number[],
    soldAtRange: null as DateRange,
    soldPriceMin: null as number | null,
    soldPriceMax: null as number | null,
    measurementValue: null as number | null,
    createdAtRange: null as DateRange,
    lastModifiedAtRange: null as DateRange,
    createdByUserIds: [] as number[],
    lastModifiedByUserIds: [] as number[],
  };
}

/** Filter values as `TableState` hands them over — `null` already replaced by `undefined`. */
type ProductCriteria = Criteria<ReturnType<typeof defaultFilters>>;

@Component({
  selector: 'app-products-list',
  imports: [
    SettlementPipe,
    GramPipe,
    FinePipe,
    DatePipe,
    SIGNAL_FORM,
    // Still needed outside the filter form: the column picker and its toggle-all bind `[ngModel]`.
    FormsModule,
    RouterLink,
    TableModule,
    ButtonDirective,
    SelectButton,
    TagModule,
    DatePickerModule,
    Checkbox,
    SelectModule,
    InputTextModule,
    InputNumberModule,
    IconFieldModule,
    InputIconModule,
    CardModule,
    ExchangeRateBar,
    ExpandPanel,
    EmptyState,
    PageHeader,
    ProductFormDialog,
    ProductDetail,
    ProductLabelDialog,
    TransferCreateDialog,
    TableStateDirective,
    InfiniteScroll,
    InfiniteScrollFooter,
    FilterPanel,
    Tooltip,
    ImagePreview,
    SkeletonModule,
    ToolbarModule,
    TenantAutocomplete,
    UserFilter,
    UserName,
  ],
  providers: [TableState],
  templateUrl: './product-list.html',
})
export class ProductList {
  /** Feeds p-inputnumber so number parsing follows the app locale, not the browser's. */
  protected readonly locale = inject(LOCALE_ID);

  // ── Dependencies ─────────────────────────────────────────────
  private readonly productsClient = inject(ProductsService);
  private readonly subscriptionsClient = inject(SubscriptionsService);
  private readonly confirmationHelper = inject(ConfirmDialogHelper);
  // Declared before `selectedColumnKeys`, whose initializer reads it via loadColumnKeys().
  private readonly storage = injectLocalStorage();
  readonly sessionStore = inject(SessionStore);
  readonly lookupService = inject(LookupData);
  readonly productsTable = inject(TableState<ProductSummaryDto>);
  protected readonly t = injectT();

  /**
   * Tailwind's `lg`, as a signal rather than a `hidden lg:inline` class on each label — why a signal
   * and not the class is one rule for the whole app, and DESIGN-SYSTEM.md owns it.
   *
   * What is this screen's alone is the threshold: these labels wrap a button to 56px tall at 390px
   * and still overflow the header row by 27px at 768px. 1024px is where every label finally fits
   * beside the title.
   */
  protected readonly actionLabelsVisible = mediaQuerySignal(BREAKPOINT.atLeastLg);

  private readonly filters = signal(defaultFilters(this.sessionStore.storeId()));

  /**
   * The `maxLength`/`max` rules are also what write the native caps onto the widgets: `[formField]`
   * rejects a `maxlength`, `min` or `max` binding of its own (NG8022), so the schema is the only
   * place those can be stated.
   */
  protected readonly filterForm = form(this.filters, (path) => {
    maxLength(path.productCode, PRODUCT_CODE_MAX_LENGTH);
    maxLength(path.productName, 200);
    min(path.soldPriceMin, 0);
    max(path.soldPriceMin, MAX_MONEY_AMOUNT);
    min(path.soldPriceMax, 0);
    max(path.soldPriceMax, MAX_MONEY_AMOUNT);
    min(path.measurementValue, 0);
    max(path.measurementValue, 999.99);
  });

  /**
   * What the table filters by — the model, minus what must not reach the query as-is. A
   * half-picked date range reads as unset because `p-datepicker` emits `[start, null]` after the
   * first click, and neither the query, the active filter badge nor the page reset should move on
   * a range the user is still choosing.
   */
  private readonly criteria = computed(() => {
    const f = this.filters();
    return {
      ...f,
      soldAtRange: completeRangeOnly(f.soldAtRange),
      createdAtRange: completeRangeOnly(f.createdAtRange),
      lastModifiedAtRange: completeRangeOnly(f.lastModifiedAtRange),
    };
  });

  // Narrows the store dropdown to stores belonging to the selected tenant (SuperAdmin only).
  protected readonly selectedTenantId = computed(() => this.filters().tenantId);
  readonly filteredStores = computed(() => {
    const stores = this.lookupService.stores();
    const tenantId = this.selectedTenantId();
    if (!tenantId) return stores;
    return stores.filter((s) => s.tenantId === tenantId);
  });

  protected readonly tenantUsers = injectTenantUsers(this.selectedTenantId);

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
  readonly hasMixedStores = computed(
    () => new Set(this.selectedProducts().map((p) => p.storeId)).size > 1,
  );

  // True when StockOfficer has selected at least one product not belonging to their assigned store.
  // StockOfficer is scoped to a single store; the backend enforces this and returns 403 StoreForbidden.
  // This signal blocks label and move operations early on the frontend to give clear feedback.
  readonly hasUnauthorizedStoreProducts = computed(() => {
    if (!this.sessionStore.isStockOfficer()) return false;
    const storeId = this.sessionStore.storeId();
    return this.selectedProducts().some((p) => p.storeId !== storeId);
  });

  // Why the bulk actions are blocked, or '' when they are not. The header and the table toolbar
  // offer the same two buttons, so the rule is written here once instead of as four ternaries whose
  // branches have to be kept in step with the `[disabled]` expression beside them.
  readonly labelBlockedReason = computed(() =>
    this.hasUnauthorizedStoreProducts() ? this.t('labels.ownStoreOnly') : '',
  );

  readonly moveBlockedReason = computed(() => {
    if (this.hasUnauthorizedStoreProducts()) return this.t('labels.ownStoreOnly');
    return this.hasMixedStores() ? this.t('productList.moveToStoreMixedStores') : '';
  });

  // Decorates a raw DTO with derived UI-only fields (translated state label/severity).
  // Shared by both table (page-at-a-time) and grid (accumulated, infinite-scroll) views.
  // The action labels are built here rather than in the template: `t()` is a dictionary lookup, not
  // a constant, and in the grid the row count grows without bound as infinite scroll accumulates.
  private readonly decorate = (p: ProductSummaryDto) => ({
    ...p,
    stateLabel: getProductStateLabel(this.t, p.state),
    stateSeverity: getProductStateSeverity(p.state),
    stateStamp: getProductStateStamp(p.state),
    editLabel: `${this.t('common.edit')} ${p.code}`,
    deleteLabel: `${this.t('common.delete')} ${p.code}`,
  });

  readonly displayItems = computed(() => this.productsTable.items().map(this.decorate));
  readonly gridItems = computed(() => this.productsTable.accumulatedItems().map(this.decorate));

  protected readonly skeletonItems = Array.from({ length: 10 });

  // ── Export ────────────────────────────────────────────────────
  // Factory (not a computed): the timestamp must reflect the moment the user clicks export,
  // not first render. A signal-less `computed` would evaluate once and cache forever, so a
  // tab left open for hours would download with a stale page-load timestamp. FilterPanel
  // resolves this at click time.
  readonly exportFileName = timestampedFileName(this.t('export.filePrefix.products'));

  /**
   * Excel export of exactly what the filters currently select — same {@link productFilters},
   * so the file cannot drift from the screen.
   */
  readonly exportFn = (): Observable<Blob> =>
    this.productsClient.exportProducts({
      ...this.productFilters(stripEmpty(this.criteria())),
      Format: 'Excel',
    });

  /** Filter half of the product query, shared by the table and the export. */
  private productFilters(f: ProductCriteria): Omit<ExportProductsParams, 'Format'> {
    const sold = formatRange(f.soldAtRange);
    const created = formatRange(f.createdAtRange);
    const lastModified = formatRange(f.lastModifiedAtRange);

    return {
      ProductCode: f.productCode,
      ProductName: f.productName,
      CategoryId: f.categoryId,
      State: f.state,
      IsPublic: f.isPublic,
      StoreId: f.storeId,
      TenantId: f.tenantId,
      PricingMode: f.pricingMode,
      MetalType: f.metalType,
      Purity: toKaratQueryValue(f.purity),
      SoldByUserIds: f.soldByUserIds,
      SoldAfter: sold?.after,
      SoldBefore: sold?.before,
      SoldPriceMin: f.soldPriceMin,
      SoldPriceMax: f.soldPriceMax,
      MeasurementValue: f.measurementValue,
      CreatedAfter: created?.after,
      CreatedBefore: created?.before,
      CreatedByUserIds: f.createdByUserIds,
      LastModifiedAfter: lastModified?.after,
      LastModifiedBefore: lastModified?.before,
      LastModifiedByUserIds: f.lastModifiedByUserIds,
    };
  }

  // ── Select options ────────────────────────────────────────────
  readonly stateOptions = computed(() => getProductStateOptions(this.t));
  readonly publicOptions = computed(() => [
    { label: this.t('productList.public'), value: true },
    { label: this.t('productList.private'), value: false },
  ]);
  readonly pricingModeOptions = computed(() => getPricingModeOptions(this.t));
  readonly metalTypeOptions = computed(() => getMetalTypeOptions(this.t));
  readonly purityGroups = computed(() => getPurityFilterGroups(this.t));

  // ── Layout helpers ────────────────────────────────────────────
  readonly viewMode = signal<'table' | 'grid'>('table');
  // The label is never drawn — the item template shows the glyph — but SelectButton reads it for
  // each option's accessible name, so an icon-only toggle still announces what it switches to.
  protected readonly viewOptions = computed(() => [
    { value: 'table', label: this.t('productList.viewTable'), icon: 'pi pi-list' },
    { value: 'grid', label: this.t('productList.viewGrid'), icon: 'pi pi-th-large' },
  ]);

  // Switches table/grid view. Grid uses a larger page size (24 vs 10) since it loads
  // via infinite-scroll accumulation rather than per-page paginator clicks — fewer,
  // larger fetches reduce round-trips while scrolling. Both reload() to start clean
  // at page 1 so accumulatedItems() doesn't carry over stale pages from the other view.
  // Explicit here, unlike the tab strips elsewhere: `params` never reads `viewMode`, so
  // the query TableState links `first` to does not change when the view does.
  protected setView(mode: 'table' | 'grid'): void {
    if (this.viewMode() === mode) return;
    this.viewMode.set(mode);
    this.productsTable.withPageSize(mode === 'grid' ? 24 : 10).reload();
  }

  readonly hasNoStores = computed(
    () => !this.lookupService.storesLoading() && this.lookupService.stores().length === 0,
  );

  private readonly preferredCurrency = computed(() => this.lookupService.preferredCurrency());
  // The symbol comes from the same place every rendered figure gets it. It was a hand-written
  // `{ TRY: ' ₺', ... }` table here, which is a currency the app can format but cannot label.
  readonly soldPriceSuffix = computed(() => ` ${currencySymbol(this.preferredCurrency())}`);

  // ── Column visibility toggle ──────────────────────────────────
  readonly selectedColumnKeys = signal<string[]>(this.loadColumnKeys());

  /**
   * Columns that state what the shop paid.
   *
   * <p>Not offered at all to anyone who may not see it, rather than offered and left empty: the
   * server withholds the values (<c>ProductConfidentiality</c>), so a seller who ticked these got two
   * blank columns — no leak, and a plain statement that there is something here they are not shown.
   * The whole design is that the figure has no visible absence either.</p>
   *
   * <p>Gated on `canSeeProductCost`, matching the server name for name: a stock officer types the
   * workmanship and the margin in when they add the piece, so hiding what they entered is not a
   * boundary.</p>
   */
  private static readonly ConfidentialColumns: ReadonlySet<string> = new Set([
    'cost',
    'profitMargin',
  ]);

  /**
   * What is ticked, narrowed to what is offered.
   *
   * <p>Filtered rather than trusted: the selection is restored from storage, so a shop owner's saved
   * layout on a shared browser, or a demotion, would otherwise keep drawing a column this person is
   * no longer offered.</p>
   */
  private readonly visibleColumnSet = computed(() => {
    const offered = new Set(this.columnOptions().map((c) => c.key));
    return new Set(this.selectedColumnKeys().filter((key) => offered.has(key)));
  });

  readonly columnOptions = computed(() =>
    this.allColumnOptions().filter(
      (c) => this.sessionStore.canSeeProductCost() || !ProductList.ConfidentialColumns.has(c.key),
    ),
  );

  private readonly allColumnOptions = computed(() => [
    { key: 'productName', label: this.t('productList.columnProductName') },
    { key: 'purity', label: this.t('productList.columnPurity') },
    { key: 'metalType', label: this.t('productList.columnMetalType') },
    { key: 'state', label: this.t('productList.columnStatus') },
    { key: 'isPublic', label: this.t('productList.columnVisibility') },
    { key: 'grossWeight', label: this.t('productList.columnWeight') },
    { key: 'netWeight', label: this.t('productList.columnNetWeight') },
    { key: 'measurementValue', label: this.t('productList.columnMeasurementValue') },
    { key: 'cost', label: this.t('productList.columnCost') },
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
    this.storage.set(COLUMN_STORAGE_KEY, JSON.stringify(keys));
  }

  /** The picker's toggle-all, measured against what is offered — never against what was saved. */
  protected readonly allColumnsShown = computed(
    () => this.visibleColumnSet().size === this.columnOptions().length,
  );
  protected readonly someColumnsShown = computed(
    () => this.visibleColumnSet().size > 0 && !this.allColumnsShown(),
  );

  protected showAllColumns(show: boolean): void {
    this.onColumnSelectionChange(show ? this.columnOptions().map((c) => c.key) : []);
  }

  private loadColumnKeys(): string[] {
    const saved = this.storage.get(COLUMN_STORAGE_KEY);
    if (!saved) return [...DEFAULT_COLUMN_KEYS];

    // The stored value is user-editable and can outlive a column-set change, so a bad parse falls
    // back rather than throwing. `storage` already absorbs storage-level failures; JSON is ours.
    try {
      const parsed: unknown = JSON.parse(saved);
      // `fixedCost` was this column's key while it showed only the fixed-cost basis. Migrated rather
      // than dropped: an unknown key is filtered out of the visible set, so a saved layout would
      // silently lose its cost column on the release that finally made it useful.
      if (Array.isArray(parsed) && parsed.length > 0)
        return (parsed as string[]).map((key) => (key === 'fixedCost' ? 'cost' : key));
    } catch {
      /* malformed JSON — fall through to the defaults */
    }
    return [...DEFAULT_COLUMN_KEYS];
  }

  // ── Subscription usage ────────────────────────────────────────
  // Only a TenantAdmin has usage limits to show. This used to return EMPTY for everyone else,
  // which rxResource turns into an error ("Resource completed before producing a value") — an
  // idle resource is what "no data to fetch" actually means.
  protected readonly usageResource = rxResource({
    params: () => (this.sessionStore.isTenantAdmin() ? 0 : undefined),
    stream: ({ params: tenantId }) => this.subscriptionsClient.getUsage(tenantId),
  });
  readonly productUsage = computed(() =>
    this.usageResource.hasValue() ? this.usageResource.value() : undefined,
  );

  // ── Dialog & drawer state ─────────────────────────────────────
  readonly dialogVisible = signal(false);
  readonly selectedProductId = signal<number | null>(null);
  readonly showLabelDialog = signal(false);
  readonly showMoveDialog = signal(false);
  // Plain signal: `ProductDetail` registers its own drawer with `ModalHistory` whenever
  // `drawerMode` is on, and wrapping the opener's signal too pushed a second entry for the same
  // drawer — Back had to be pressed twice here and once on the five other screens that open it.
  readonly detailDrawerVisible = signal(false);
  readonly selectedProductShortCode = signal<string | null>(null);
  private readonly productDetailComponent = viewChild(ProductDetail);

  /**
   * Scanning a code from the list opens that product.
   *
   * Only the two dialogs with text fields have to be named here. The transfer dialog scans for
   * itself, and it registers with the reader after this list did — the last surface to register
   * wins, so it takes the reader on open and hands it straight back on close, with nothing to
   * declare on either side.
   */
  private readonly scanner = injectScanner({
    enabled: computed(() => !this.dialogVisible() && !this.showLabelDialog()),
    handle: (code) => this.openDetailByShortCode(code),
  });

  // ── Lifecycle ─────────────────────────────────────────────────
  constructor() {
    // withSelection() tracks selection by product ID so checked rows survive
    // filter changes and page navigation — the ID set is preserved across reloads.
    // (Called explicitly below so intent is visible even though the default id selector
    // already keys on `.id`.)
    this.productsTable
      .connectSource({
        criteria: this.criteria,
        clear: () => this.filters.set(defaultFilters(this.sessionStore.storeId())),
        params: (f, page): GetProductsParams => ({ ...page, ...this.productFilters(f) }),
        fetch: (params) => this.productsClient.getProducts(params),
      })
      .withSelection()
      // The grid renders accumulatedItems, the table renders items — so what the filter panel's
      // refresh button has to do differs between the two views this one state feeds.
      .withInfiniteScroll(() => this.viewMode() === 'grid');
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
    this.detailDrawerVisible.set(true);
    if (sameCode) this.productDetailComponent()?.reloadProduct();
  }

  /**
   * Picking a tenant invalidates the store and every user filter — they name rows of the tenant
   * being left. One model write, so one criteria change and one debounced refetch; the old
   * `emitEvent: false` juggling existed only to keep four control writes from firing four.
   */
  protected onTenantChange(tenantId: number | null): void {
    this.filters.update((f) => ({
      ...f,
      tenantId,
      storeId: null,
      createdByUserIds: [],
      lastModifiedByUserIds: [],
      soldByUserIds: [],
    }));
  }

  // Same model field as the multiselect, so a picked user survives switching between the two widgets.
}
