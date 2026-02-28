import { CommonModule } from '@angular/common';
import { Component, computed, inject, OnInit, signal, viewChild } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import {
  ProductDto,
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
import { ProductDetail } from '@features/products/product-detail/product-detail';
import { PageHeaderComponent } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { FloatLabelModule } from 'primeng/floatlabel';
import { IconFieldModule } from 'primeng/iconfield';
import { InputIconModule } from 'primeng/inputicon';
import { InputTextModule } from 'primeng/inputtext';
import { SelectModule } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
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
    CommonModule,
    ReactiveFormsModule,
    RouterLink,
    TableModule,
    ButtonModule,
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
  ],
  providers: [TableState],
  templateUrl: './product-list.html',
})
export class ProductListComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly api = inject(ProductsClient);
  private readonly subscriptionsClient = inject(SubscriptionsClient);
  private readonly confirmationHelper = inject(ConfirmDialogHelper);
  readonly sessionStore = inject(SessionStore);
  readonly lookupService = inject(LookupDataService);
  readonly productsTable = inject(TableState<ProductDto>);
  protected readonly t = injectT();

  readonly filterForm = this.fb.group({
    searchTerm: [null],
    categoryId: [null as number | null],
    state: [null as ProductState | null],
    isPublic: [null as boolean | null],
    storeId: [null as number | null],
    tenantName: [null as string | null],
  });

  readonly dialogVisible = signal(false);
  readonly selectedProductId = signal<number | null>(null);

  // Product detail modal signals
  readonly detailDialogVisible = signal(false);
  readonly selectedProductShortCode = signal<string | null>(null);
  private readonly productDetailComponent = viewChild(ProductDetail);

  readonly displayItems = computed(() =>
    this.productsTable.items().map((p) => ({
      ...p,
      stateLabel: getProductStateLabel(this.t, p.state),
      stateSeverity: getProductStateSeverity(p.state),
    })),
  );

  stateOptions = computed(() => getProductStateOptions(this.t));
  publicOptions = computed(() => [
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

  openDetailModal(product: ProductDto) {
    if (!product?.shortCode) return;
    this.selectedProductShortCode.set(product.shortCode);
    this.detailDialogVisible.set(true);
  }

  confirmDelete(product: ProductDto) {
    this.confirmationHelper.confirmDelete(() => this.api.deleteProduct(product.id), {
      message: this.t('productList.confirmDelete', { code: product.code }),
      onSuccess: () => this.productsTable.reload(),
    });
  }
}
