import { CommonModule } from '@angular/common';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Client, ProductDto } from '@core/api/api-client';
import { LookupDataService } from '@core/data/lookup-data.service';
import { ConfirmationHelper } from '@core/services/confirmation.helper';
import { SessionStore } from '@core/state';
import { TableState } from '@core/ui';
import { TableStateDirective } from '@core/ui/table-state.directive';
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
import { ProductFormDialog } from './product-form-dialog/product-form-dialog';
import {
  getProductStateLabel,
  getProductStateSeverity,
  PRODUCT_STATE_OPTIONS,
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
    ProductFormDialog,
    TableStateDirective,
  ],
  providers: [TableState],
  templateUrl: './products-list.html',
})
export class ProductsListComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly api = inject(Client);
  private readonly confirmationHelper = inject(ConfirmationHelper);
  readonly sessionStore = inject(SessionStore);
  readonly lookupService = inject(LookupDataService);
  readonly productsTable = inject(TableState<ProductDto>);

  // Dialog state
  readonly dialogVisible = signal(false);
  public readonly selectedProductId = signal<number | null>(null);

  readonly filterForm: FormGroup = this.fb.group({
    searchTerm: [null],
    categoryId: [null],
    state: [null],
    isPublic: [null],
    storeId: [null],
    tenantName: [null], // SuperAdmin only
  });

  readonly displayItems = computed(() =>
    this.productsTable.items().map((p) => ({
      ...p,
      stateLabel: getProductStateLabel(p.state),
      stateSeverity: getProductStateSeverity(p.state),
    }))
  );

  stateOptions = PRODUCT_STATE_OPTIONS;
  publicOptions = [
    { label: 'Herkese Açık', value: true },
    { label: 'Gizli', value: false },
  ];

  readonly gridCount = this.sessionStore.isSuperAdmin()
    ? Object.keys(this.filterForm.controls).length
    : Math.max(1, Object.keys(this.filterForm.controls).length - 1);

  ngOnInit() {
    this.productsTable
      .connectSource((standardArgs) => {
        const f = this.productsTable.value();
        // const f = this.filterForm.getRawValue();
        // const f = this.productsTable.queryValue(this.filterForm);
        return this.api.getProducts(
          f.categoryId,
          f.state,
          f.isPublic,
          f.storeId,
          f.tenantName,
          ...standardArgs
        );
      })
      .withFilter(this.filterForm);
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
  }

  confirmDelete(product: ProductDto) {
    this.confirmationHelper.confirmDelete(() => this.api.deleteProduct(product.id), {
      message: `"${product.code}" kodlu ürünü silmek istediğinize emin misiniz?`,
      onSuccess: () => this.productsTable.reload(),
    });
  }
}
