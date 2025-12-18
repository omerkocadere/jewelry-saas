import { CommonModule } from '@angular/common';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { Client, ProductDto } from '@core/api/api-client';
import { LookupDataService } from '@core/data';
import { ConfirmationHelper } from '@core/services/confirmation.helper';
import { MessageHelper } from '@core/services/message.helper';
import { SessionStore } from '@core/state';
import { TableState } from '@core/ui';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { DialogModule } from 'primeng/dialog';
import { FloatLabelModule } from 'primeng/floatlabel';
import { IconFieldModule } from 'primeng/iconfield';
import { InputIconModule } from 'primeng/inputicon';
import { InputTextModule } from 'primeng/inputtext';
import { SelectModule } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { ToastModule } from 'primeng/toast';
import { ProductFormComponent } from './product-form';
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
    DialogModule,
    ProductFormComponent,
  ],
  providers: [TableState],
  templateUrl: './products-list.html',
})
export class ProductsListComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly api = inject(Client);
  private readonly messageHelper = inject(MessageHelper);
  private readonly confirmationHelper = inject(ConfirmationHelper);
  readonly sessionStore = inject(SessionStore);
  readonly lookupService = inject(LookupDataService);
  readonly productsTable = inject(TableState<ProductDto>);

  // Dialog state
  readonly displayDialog = signal(false);
  public readonly selectedProductId = signal<number | null>(null);

  // Stores for filter
  // readonly stores = signal<StoreDto[]>([]);
  readonly filterForm: FormGroup = this.fb.group({
    searchTerm: [null],
    categoryId: [null],
    state: [null],
    isPublic: [null],
    storeId: [null], // Added store filter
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

  ngOnInit() {
    this.productsTable
      .connectSource(this.api.getProducts.bind(this.api))
      .withFilter(this.filterForm);
  }

  openCreateDialog() {
    this.selectedProductId.set(null);
    this.displayDialog.set(true);
  }

  openEditDialog(id: number) {
    this.selectedProductId.set(id);
    this.displayDialog.set(true);
  }

  onDialogHide() {
    this.displayDialog.set(false);
    this.selectedProductId.set(null);
  }

  onProductSaved() {
    this.displayDialog.set(false);
    this.productsTable.reload();
    this.messageHelper.success('Ürün başarıyla kaydedildi.');
  }

  confirmDelete(product: ProductDto) {
    this.confirmationHelper.confirmDelete(() => this.api.deleteProduct(product.id), {
      message: `"${product.code}" kodlu ürünü silmek istediğinize emin misiniz?`,
      onSuccess: () => this.productsTable.reload(),
    });
  }
}
