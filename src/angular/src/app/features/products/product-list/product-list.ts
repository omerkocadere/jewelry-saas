import { DOCUMENT } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import {
  Component,
  computed,
  DestroyRef,
  inject,
  Injector,
  linkedSignal,
  OnInit,
  signal,
  viewChild,
} from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, FormsModule, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import {
  API_BASE_URL,
  GenerateProductLabelsCommand,
  GenerateProductLabelsZplCommand,
  LabelSheetSize,
  LabelType,
  MetalType,
  PricingMode,
  ProductsClient,
  ProductState,
  ProductSummaryDto,
  SettingsClient,
  SubscriptionsClient,
  UsageInfoDto,
} from '@core/api/api-client';
import { LookupDataService } from '@core/data/lookup-data.service';
import { injectT } from '@core/i18n';
import { BarcodeScannerService } from '@core/services/barcode-scanner.service';
import { ConfirmDialogHelper } from '@core/services/confirm-dialog.helper';
import { ToastHelper } from '@core/services/toast.helper';
import { ZebraPrintService } from '@core/services/zebra-print.service';
import { SessionStore } from '@core/state';
import { TableState, TableStateDirective } from '@core/ui';
import { createModalHistorySync, ModalHistorySync } from '@core/utils/modal-history.utils';
import { ProductDetail } from '@features/products/product-detail/product-detail';
import { ExchangeRateBarComponent } from '@shared/components/exchange-rate-bar/exchange-rate-bar';
import { ExpandPanel } from '@shared/components/expand-panel/expand-panel';
import { TenantAutocompleteComponent } from '@shared/components/tenant-autocomplete/tenant-autocomplete';
import { AppCurrencyPipe } from '@shared/pipes/app-currency.pipe';
import { PageHeaderComponent } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { ButtonGroup } from 'primeng/buttongroup';
import { CardModule } from 'primeng/card';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { DialogModule } from 'primeng/dialog';
import { FloatLabelModule } from 'primeng/floatlabel';
import { IconFieldModule } from 'primeng/iconfield';
import { InputIconModule } from 'primeng/inputicon';
import { InputNumberModule } from 'primeng/inputnumber';
import { InputTextModule } from 'primeng/inputtext';
import { MessageModule } from 'primeng/message';
import { PaginatorModule, PaginatorState } from 'primeng/paginator';
import { SelectModule } from 'primeng/select';
import { SkeletonModule } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { ToolbarModule } from 'primeng/toolbar';
import { TooltipModule } from 'primeng/tooltip';
import { EMPTY } from 'rxjs';
import { ProductFormDialog } from '../product-form-dialog/product-form-dialog';
import {
  getProductStateLabel,
  getProductStateOptions,
  getProductStateSeverity,
} from './product-helpers';

@Component({
  selector: 'app-products-list',
  imports: [
    AppCurrencyPipe,
    ReactiveFormsModule,
    FormsModule,
    RouterLink,
    TableModule,
    ButtonModule,
    ButtonGroup,
    TagModule,
    SelectModule,
    InputTextModule,
    InputNumberModule,
    IconFieldModule,
    InputIconModule,
    ConfirmDialogModule,
    DialogModule,
    FloatLabelModule,
    CardModule,
    ExchangeRateBarComponent,
    ExpandPanel,
    PageHeaderComponent,
    ProductFormDialog,
    ProductDetail,
    TableStateDirective,
    PaginatorModule,
    TooltipModule,
    SkeletonModule,
    MessageModule,
    ToolbarModule,
    TenantAutocompleteComponent,
  ],
  providers: [TableState],
  templateUrl: './product-list.html',
})
export class ProductListComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);
  private readonly api = inject(ProductsClient);
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(API_BASE_URL);
  private readonly document = inject(DOCUMENT);
  private readonly subscriptionsClient = inject(SubscriptionsClient);
  private readonly settingsClient = inject(SettingsClient);
  private readonly toastHelper = inject(ToastHelper);
  private readonly confirmationHelper = inject(ConfirmDialogHelper);
  readonly zebraPrint = inject(ZebraPrintService);
  readonly sessionStore = inject(SessionStore);
  readonly lookupService = inject(LookupDataService);
  readonly productsTable = inject(TableState<ProductSummaryDto>);
  protected readonly t = injectT();

  readonly filterForm = this.fb.group({
    searchTerm: [null],
    categoryId: [null as number | null],
    state: [null as ProductState | null],
    isPublic: [null as boolean | null],
    storeId: [null as number | null],
    tenantId: [null as number | null],
    pricingMode: [null as PricingMode | null],
    metalType: [null as MetalType | null],
  });

  readonly viewMode = signal<'table' | 'grid'>('table');
  protected readonly skeletonItems = Array.from({ length: 10 });
  readonly dialogVisible = signal(false);
  readonly selectedProductId = signal<number | null>(null);

  // Label printing signals
  readonly showLabelDialog = signal(false);
  readonly selectedLabelType = signal<LabelType>('Flag');
  readonly selectedSheetSize = signal<LabelSheetSize>('None');
  readonly labelActionInProgress = signal(false);
  readonly savingDefaults = signal(false);
  readonly printCount = signal(1);
  readonly isRfidMode = computed(() => this.selectedLabelType() === 'Rfid');
  // Lazy-loaded per-component — not fetched at app startup like lookup data.
  // Backend returns {null, null} when no preferences are saved (or for SuperAdmin),
  // which causes the UI to keep its own hard-coded defaults ('Flag' / 'None').
  private readonly labelDefaultsResource = rxResource({
    stream: () => this.settingsClient.getLabelDefaults(),
  });
  // Move to store dialog state
  readonly showMoveDialog = signal(false);
  readonly targetStoreId = signal<number | null>(null);
  readonly movingInProgress = signal(false);
  // linkedSignal: resets to [] automatically whenever items() changes (page/filter change).
  // WritableSignal — PrimeNG [(selection)] can still write to it directly.
  readonly selectedProducts = linkedSignal<ProductSummaryDto[], ProductSummaryDto[]>({
    source: () => this.productsTable.items(),
    computation: () => [],
  });

  readonly labelTypeOptions = computed<{ label: string; value: LabelType }[]>(() => [
    { label: this.t('labels.typeFlag'), value: 'Flag' },
    { label: this.t('labels.typeRfid'), value: 'Rfid' },
  ]);

  readonly sheetSizeOptions = computed<{ label: string; value: LabelSheetSize }[]>(() => [
    { label: this.t('labels.sheetThermal'), value: 'None' },
    { label: 'A4', value: 'A4' },
    { label: 'A5', value: 'A5' },
    { label: 'Letter', value: 'Letter' },
  ]);

  // Product detail modal signals
  readonly detailDrawerVisible = signal(false);
  readonly selectedProductShortCode = signal<string | null>(null);
  private readonly productDetailComponent = viewChild(ProductDetail);
  private readonly detailModalHistorySync: ModalHistorySync;

  constructor() {
    this.detailModalHistorySync = createModalHistorySync({
      destroyRef: this.destroyRef,
      injector: this.injector,
      modalState: 'productDetail',
      isVisible: this.detailDrawerVisible,
      close: () => {
        this.detailDrawerVisible.set(false);
      },
    });

    inject(BarcodeScannerService)
      .scans$()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((code) => this.openDetailByShortCode(code));
  }

  readonly displayItems = computed(() =>
    this.productsTable.items().map((p) => ({
      ...p,
      stateLabel: getProductStateLabel(this.t, p.state),
      stateSeverity: getProductStateSeverity(p.state),
    })),
  );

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

  // Show a "no store" prompt when a TenantAdmin has no stores yet.
  // storesLoading guard prevents a flash of the empty state on first load.
  // Only for TenantAdmin — TenantStaff cannot create stores so hiding the product list
  // and showing an inaccessible CTA would be confusing and incorrect.
  readonly hasNoStores = computed(
    () =>
      this.sessionStore.isTenantAdmin() &&
      !this.lookupService.storesLoading() &&
      this.lookupService.stores().length === 0,
  );

  // SuperAdmin sees all filter controls. Non-SuperAdmin hides the tenantId filter.
  readonly gridCount = computed(
    () => Object.keys(this.filterForm.controls).length - (this.sessionStore.isSuperAdmin() ? 0 : 1),
  );

  protected readonly usageResource = rxResource<UsageInfoDto, boolean>({
    // Backend requires TenantAdminOrSuperAdmin policy.
    // Only TenantAdmin needs usage info on this page; SuperAdmin and TenantStaff skip.
    params: () => this.sessionStore.isTenantAdmin(),
    stream: ({ params: isTenantAdmin }) => {
      if (!isTenantAdmin) {
        return EMPTY;
      }
      return this.subscriptionsClient.getUsage(0);
    },
  });

  // Computed usage values
  readonly productUsage = computed(() =>
    this.usageResource.hasValue() ? this.usageResource.value() : undefined,
  );

  ngOnInit() {
    // MetalType is only meaningful for GramBased products.
    // Disable the control to prevent user interaction when not applicable,
    // and reset its value to null whenever the user moves away from GramBased.
    // Note: TableState uses getRawValue() which includes disabled controls,
    // but the null value is stripped by removeNulls() so no metalType filter reaches the API.
    const metalCtrl = this.filterForm.controls.metalType;
    if (this.filterForm.controls.pricingMode.value !== 'GramBased') {
      metalCtrl.disable({ emitEvent: false });
    }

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

    this.productsTable.withFilter(this.filterForm).connectSource((f, args) => {
      return this.api.getProducts(
        f.categoryId,
        f.state,
        f.isPublic,
        f.storeId,
        f.tenantId,
        f.pricingMode,
        f.metalType,
        ...args,
      );
    });
  }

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
    // If product detail modal is open, reload it to show updated data
    this.productDetailComponent()?.reloadProduct();
  }

  onDetailProductSaved() {
    // Detail component already reloaded its own resource before emitting.
    // Only the table needs a refresh here — calling reloadProduct() again
    // would trigger a redundant second HTTP request.
    this.productsTable.reload();
  }

  openDetailByShortCode(shortCode: string | null | undefined) {
    if (!shortCode) return;
    const sameCode = this.selectedProductShortCode() === shortCode;
    this.selectedProductShortCode.set(shortCode);
    if (!this.detailDrawerVisible()) {
      this.detailDrawerVisible.set(true);
      this.detailModalHistorySync.pushEntry();
    }
    // If the same product is opened again (dialog already open or same code as last time),
    // force a fresh fetch since shortCode input didn't change (resource won't auto-refetch).
    // For a different code, the shortCode input change already drives a fresh resource fetch.
    if (sameCode) {
      this.productDetailComponent()?.reloadProduct();
    }
  }

  confirmDelete(product: ProductSummaryDto) {
    this.confirmationHelper.confirmDelete(() => this.api.deleteProduct(product.id), {
      message: this.t('productList.confirmDelete', { code: product.code }),
      onSuccess: () => this.productsTable.reload(),
    });
  }

  bulkDelete(): void {
    const selected = this.selectedProducts();
    if (selected.length === 0) return;

    this.confirmationHelper.confirmDelete(
      () => this.api.bulkSoftDeleteProducts({ productIds: selected.map((p) => p.id) }),
      {
        header: this.t('productList.bulkDeleteHeader'),
        message: this.t('productList.bulkDeleteConfirm', { count: selected.length }),
        successMessage: this.t('productList.bulkDeleteSuccess', { count: selected.length }),
        onSuccess: () => {
          this.selectedProducts.set([]);
          this.productsTable.reload();
        },
      },
    );
  }

  openMoveDialog(): void {
    this.targetStoreId.set(null);
    this.showMoveDialog.set(true);
  }

  moveToStore(): void {
    const storeId = this.targetStoreId();
    const selected = this.selectedProducts();
    if (!storeId || selected.length === 0) return;

    this.movingInProgress.set(true);
    this.api
      .bulkMoveProductsToStore({ productIds: selected.map((p) => p.id), targetStoreId: storeId })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => {
          this.toastHelper.success(this.t('productList.moveSuccess', { count: result.movedCount }));
          this.showMoveDialog.set(false);
          this.selectedProducts.set([]);
          this.productsTable.reload();
          this.movingInProgress.set(false);
        },
        error: () => this.movingInProgress.set(false),
      });
  }

  openLabelDialog() {
    const defaults = this.labelDefaultsResource.value();
    if (defaults?.defaultLabelType) {
      this.selectedLabelType.set(defaults.defaultLabelType);
    }
    if (defaults?.defaultLabelSheetSize) {
      this.selectedSheetSize.set(defaults.defaultLabelSheetSize);
    }
    // detect() sets status='checking' synchronously before its first await, so the
    // dialog's Send button already shows a loading spinner on first render — no separate
    // "checking" message needed, and no 3s freeze blocking dialog open.
    void this.zebraPrint.detect();
    this.showLabelDialog.set(true);
  }

  private resolveLabelProductIds(): number[] {
    return this.selectedProducts().map((p) => p.id);
  }

  downloadPdf() {
    const ids = this.resolveLabelProductIds();
    if (!ids.length) return;

    this.labelActionInProgress.set(true);
    // ProductsClient.generateLabels() cannot be used: NSwag's Angular template generates
    // processGenerateLabels() which calls blobToText()→JSON.parse() on the binary PDF,
    // corrupting it. Raw HttpClient with responseType:'blob' is the correct approach.
    const body: GenerateProductLabelsCommand = {
      productIds: ids,
      labelType: this.selectedLabelType(),
      sheetSize: this.selectedSheetSize(),
    };

    this.http
      .post(`${this.baseUrl}/api/Products/labels`, body, {
        responseType: 'blob',
        headers: { 'Content-Type': 'application/json', Accept: 'application/pdf' },
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (blob) => {
          const url = URL.createObjectURL(blob);
          const a = this.document.createElement('a');
          a.href = url;
          a.download = `etiketler-${new Date().toISOString().slice(0, 10)}.pdf`;
          // Anchor must be in the DOM for Safari to honour the download attribute on click().
          this.document.body.appendChild(a);
          a.click();
          a.remove();
          // Revoke after a short delay to ensure the browser has initiated the download.
          setTimeout(() => URL.revokeObjectURL(url), 1000);
          this.labelActionInProgress.set(false);
          this.showLabelDialog.set(false);
        },
        error: () => this.labelActionInProgress.set(false),
      });
  }

  sendToPrinter() {
    const ids = this.resolveLabelProductIds();
    if (!ids.length) return;

    this.labelActionInProgress.set(true);
    const command: GenerateProductLabelsZplCommand = {
      productIds: ids,
      printCount: this.printCount(),
    };
    // Bypass the NSwag client: it generates JSON.parse() on the 200 response,
    // but the backend returns raw ZPL text — JSON.parse("^XA...") throws.
    this.http
      .post(`${this.baseUrl}/api/Products/labels/zpl`, command, {
        responseType: 'text',
        headers: { 'Content-Type': 'application/json', Accept: 'application/zpl' },
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: async (zpl) => {
          try {
            await this.zebraPrint.sendZpl(zpl);
            this.toastHelper.success(this.t('labels.printerSendSuccess', { count: ids.length }));
            this.showLabelDialog.set(false);
          } catch {
            this.toastHelper.error(this.t('labels.printerSendError'));
          } finally {
            this.labelActionInProgress.set(false);
          }
        },
        error: (err) => {
          console.error(err);
          this.toastHelper.error(this.t('labels.printerSendError'));
          this.labelActionInProgress.set(false);
        },
      });
  }

  saveAsDefault() {
    this.savingDefaults.set(true);
    this.settingsClient
      .updateLabelDefaults({
        defaultLabelType: this.selectedLabelType(),
        defaultLabelSheetSize: this.selectedSheetSize(),
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.toastHelper.success(this.t('labels.defaultsSaved'));
          this.labelDefaultsResource.reload();
          this.savingDefaults.set(false);
        },
        error: () => this.savingDefaults.set(false),
      });
  }

  onGridPageChange(event: PaginatorState) {
    const first = event.first ?? 0;
    const rows = event.rows ?? this.productsTable.pageSize();
    this.productsTable.page.set(Math.floor(first / rows) + 1);
    this.productsTable.first.set(first);
    if (rows !== this.productsTable.pageSize()) {
      this.productsTable.pageSize.set(rows);
    }
  }
}
