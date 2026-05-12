import { CommonModule } from '@angular/common';
import { Component, computed, inject, linkedSignal, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import {
  BulkPermanentDeleteProductsCommand,
  DeletedProductDto,
  EmptyTrashCommand,
  ProductsClient,
} from '@core/api/api-client';
import { LookupDataService } from '@core/data/lookup-data.service';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper } from '@core/services/confirm-dialog.helper';
import { ToastHelper } from '@core/services/toast.helper';
import { SessionStore } from '@core/state';
import { TableState } from '@core/ui';
import { TableStateDirective } from '@core/ui/table-state.directive';
import { ProductDetail } from '@features/products/product-detail/product-detail';
import { TenantAutocompleteComponent } from '@shared/components/tenant-autocomplete/tenant-autocomplete';
import { PrimeNGTagSeverity } from '@shared/types/primeng.types';
import { PageHeaderComponent } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { DrawerModule } from 'primeng/drawer';
import { FloatLabelModule } from 'primeng/floatlabel';
import { IconFieldModule } from 'primeng/iconfield';
import { InputIconModule } from 'primeng/inputicon';
import { InputTextModule } from 'primeng/inputtext';
import { MessageModule } from 'primeng/message';
import { SelectModule } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { ToastModule } from 'primeng/toast';
import { TooltipModule } from 'primeng/tooltip';

@Component({
  selector: 'app-products-trash',
  imports: [
    CommonModule,
    ReactiveFormsModule,
    TableModule,
    ButtonModule,
    TagModule,
    SelectModule,
    InputTextModule,
    IconFieldModule,
    InputIconModule,
    ConfirmDialogModule,
    ToastModule,
    FloatLabelModule,
    CardModule,
    MessageModule,
    PageHeaderComponent,
    TableStateDirective,
    TooltipModule,
    TenantAutocompleteComponent,
    DrawerModule,
    ProductDetail,
  ],
  providers: [TableState],
  templateUrl: './product-trash.html',
})
export class ProductTrashComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly api = inject(ProductsClient);
  private readonly messageHelper = inject(ToastHelper);
  private readonly confirmationHelper = inject(ConfirmDialogHelper);
  private readonly router = inject(Router);
  readonly sessionStore = inject(SessionStore);
  readonly lookupService = inject(LookupDataService);
  readonly trashTable = inject(TableState<DeletedProductDto>);
  protected readonly t = injectT();

  readonly filterForm = this.fb.group({
    searchTerm: [null],
    storeId: [null as number | null],
    tenantId: [null as number | null],
  });

  readonly displayItems = computed(() =>
    this.trashTable.items().map((p) => ({
      ...p,
      remainingDaysText: this.t('productTrash.daysRemaining', { days: p.remainingDays }),
      remainingDaysSeverity: this.getRemainingDaysSeverity(p.remainingDays),
    })),
  );

  readonly gridCount = computed(() => (this.sessionStore.isSuperAdmin() ? 4 : 3));

  /** Dynamic colspan for the empty message row (adjusts for conditional checkbox and store columns). */
  readonly tableColspan = computed(() => {
    let cols = 6; // image + code + category + deletedAt + remaining + actions
    if (this.sessionStore.isAnyAdmin()) cols += 2; // checkbox + store column
    return cols;
  });

  // Detail drawer state
  readonly detailDrawerVisible = signal(false);
  readonly selectedProductId = signal<number | null>(null);

  // linkedSignal: resets to [] automatically whenever items() changes (page/filter change).
  // WritableSignal — PrimeNG [(selection)] can still write to it directly.
  readonly selectedProducts = linkedSignal<DeletedProductDto[], DeletedProductDto[]>({
    source: () => this.trashTable.items(),
    computation: () => [],
  });

  ngOnInit(): void {
    this.trashTable.withFilter(this.filterForm).connectSource((f, args) => {
      return this.api.getDeletedProducts(f.storeId, f.tenantId, ...args);
    });
  }

  clearFilters(): void {
    this.trashTable.reset();
  }

  openDetail(product: DeletedProductDto): void {
    this.selectedProductId.set(product.id);
    this.detailDrawerVisible.set(true);
  }

  backToProducts(): void {
    void this.router.navigate(['/products']);
  }

  restoreProduct(product: DeletedProductDto): void {
    if (!product.canRestore) {
      this.messageHelper.error(
        this.t('productTrash.cannotRestore'),
        this.t('productTrash.expiredPeriod'),
      );
      return;
    }

    this.confirmationHelper.confirmAction(() => this.api.restoreProduct(product.id), {
      message: this.t('productTrash.restoreConfirm', { code: product.code }),
      header: this.t('productTrash.restoreHeader'),
      severity: 'help',
      successMessage: this.t('productTrash.restoreSuccess', { code: product.code }),
      messageHeader: this.t('productTrash.restoreSuccessHeader'),
      onSuccess: () => this.trashTable.reload(),
    });
  }

  permanentDeleteProduct(product: DeletedProductDto): void {
    this.confirmationHelper.confirmDelete(() => this.api.permanentDeleteProduct(product.id), {
      message: this.t('productTrash.permanentDeleteConfirm', { code: product.code }),
      header: this.t('productTrash.permanentDeleteHeader'),
      onSuccess: () => {
        this.trashTable.reload();
      },
    });
  }

  bulkPermanentDelete(): void {
    const selected = this.selectedProducts();
    if (selected.length === 0) return;

    const command: BulkPermanentDeleteProductsCommand = {
      productIds: selected.map((p) => p.id),
    };

    this.confirmationHelper.confirmDelete(() => this.api.bulkPermanentDeleteProducts(command), {
      message: this.t('productTrash.bulkDeleteConfirm', { count: selected.length }),
      header: this.t('productTrash.bulkDeleteHeader'),
      onSuccess: () => this.trashTable.reload(),
    });
  }

  emptyTrash(): void {
    const command: EmptyTrashCommand = {
      storeId: this.filterForm.value.storeId ?? undefined,
      tenantId: this.filterForm.value.tenantId ?? undefined,
    };

    this.confirmationHelper.confirmDelete(() => this.api.emptyTrash(command), {
      message: this.t('productTrash.emptyTrashConfirm'),
      header: this.t('productTrash.emptyTrashHeader'),
      confirmPhrase: this.t('productTrash.emptyTrashConfirmPhrase'),
      onSuccess: () => this.trashTable.reload(),
    });
  }

  private getRemainingDaysSeverity(remainingDays: number): PrimeNGTagSeverity {
    if (remainingDays > 15) return 'success';
    if (remainingDays > 7) return 'warn';
    return 'danger';
  }
}
