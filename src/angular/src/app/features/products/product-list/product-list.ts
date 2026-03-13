import { AppCurrencyPipe } from '@shared/pipes/app-currency.pipe';
import {
  Component,
  computed,
  DestroyRef,
  inject,
  Injector,
  OnInit,
  signal,
  viewChild,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import {
  ProductSummaryDto,
  ProductsClient,
  ProductState,
  SubscriptionsClient,
  UsageInfoDto,
} from '@core/api/api-client';
import { LookupDataService } from '@core/data/lookup-data.service';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper } from '@core/services/confirm-dialog.helper';
import { SessionStore } from '@core/state';
import { TableState, TableStateDirective } from '@core/ui';
import { createModalHistorySync, ModalHistorySync } from '@core/utils/modal-history.utils';
import { ProductDetail } from '@features/products/product-detail/product-detail';
import { PageHeaderComponent } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { ButtonGroup } from 'primeng/buttongroup';
import { CardModule } from 'primeng/card';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { FloatLabelModule } from 'primeng/floatlabel';
import { IconFieldModule } from 'primeng/iconfield';
import { InputIconModule } from 'primeng/inputicon';
import { InputTextModule } from 'primeng/inputtext';
import { PaginatorModule, PaginatorState } from 'primeng/paginator';
import { SelectModule } from 'primeng/select';
import { SkeletonModule } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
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
    RouterLink,
    TableModule,
    ButtonModule,
    ButtonGroup,
    TagModule,
    SelectModule,
    InputTextModule,
    IconFieldModule,
    InputIconModule,
    ConfirmDialogModule,
    FloatLabelModule,
    CardModule,
    PageHeaderComponent,
    ProductFormDialog,
    ProductDetail,
    TableStateDirective,
    PaginatorModule,
    TooltipModule,
    SkeletonModule,
  ],
  providers: [TableState],
  templateUrl: './product-list.html',
})
export class ProductListComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);
  private readonly api = inject(ProductsClient);
  private readonly subscriptionsClient = inject(SubscriptionsClient);
  private readonly confirmationHelper = inject(ConfirmDialogHelper);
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
    tenantName: [null as string | null],
  });

  readonly viewMode = signal<'table' | 'grid'>('table');
  protected readonly skeletonItems = Array.from({ length: 10 });
  readonly dialogVisible = signal(false);
  readonly selectedProductId = signal<number | null>(null);

  // Product detail modal signals
  readonly detailDialogVisible = signal(false);
  readonly selectedProductShortCode = signal<string | null>(null);
  private readonly productDetailComponent = viewChild(ProductDetail);
  private readonly detailModalHistorySync: ModalHistorySync;

  constructor() {
    this.detailModalHistorySync = createModalHistorySync({
      destroyRef: this.destroyRef,
      injector: this.injector,
      modalState: 'productDetail',
      isVisible: this.detailDialogVisible,
      close: () => {
        this.detailDialogVisible.set(false);
      },
    });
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

  readonly gridCount = computed(() =>
    this.sessionStore.isSuperAdmin()
      ? Object.keys(this.filterForm.controls).length + 1
      : Object.keys(this.filterForm.controls).length,
  );

  protected readonly usageResource = rxResource<UsageInfoDto, void>({
    stream: () => {
      // Only fetch usage if user is NOT a TenantAdmin
      if (this.sessionStore.isSuperAdmin()) {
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
    this.productsTable.withFilter(this.filterForm).connectSource((f, args) => {
      return this.api.getProducts(
        f.categoryId,
        f.state,
        f.isPublic,
        f.storeId,
        f.tenantName,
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

  openDetailModal(product: ProductSummaryDto) {
    if (!product?.shortCode) return;
    if (this.detailDialogVisible()) {
      // Modal already open — just swap the product without adding another history entry
      this.selectedProductShortCode.set(product.shortCode);
      return;
    }
    this.selectedProductShortCode.set(product.shortCode);
    this.detailDialogVisible.set(true);
    this.detailModalHistorySync.pushEntry();
  }

  confirmDelete(product: ProductSummaryDto) {
    this.confirmationHelper.confirmDelete(() => this.api.deleteProduct(product.id), {
      message: this.t('productList.confirmDelete', { code: product.code }),
      onSuccess: () => this.productsTable.reload(),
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
