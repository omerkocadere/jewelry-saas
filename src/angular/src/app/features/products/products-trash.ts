import { CommonModule } from '@angular/common';
import { Component, computed, inject, OnInit } from '@angular/core';
import { FormBuilder, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { Client, DeletedProductDto } from '@core/api/api-client';
import { ConfirmationHelper } from '@core/services/confirmation.helper';
import { MessageHelper } from '@core/services/message.helper';
import { SessionStore } from '@core/state';
import { TableState } from '@core/ui';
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
import { ToastModule } from 'primeng/toast';
import { LookupDataService } from '@core/data/lookup-data.service';
import { TableStateDirective } from '@core/ui/table-state.directive';
import { getProductStateLabel, getProductStateSeverity } from './product-helpers';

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
    TableStateDirective,
  ],
  providers: [TableState],
  templateUrl: './products-trash.html',
})
export class ProductsTrashComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly api = inject(Client);
  private readonly messageHelper = inject(MessageHelper);
  private readonly confirmationHelper = inject(ConfirmationHelper);
  readonly sessionStore = inject(SessionStore);
  readonly lookupService = inject(LookupDataService);
  readonly trashTable = inject(TableState<DeletedProductDto>);

  readonly filterForm: FormGroup = this.fb.group({
    searchTerm: [null],
    storeId: [null],
    tenantName: [null],
  });

  readonly displayItems = computed(() =>
    this.trashTable.items().map((p) => ({
      ...p,
      stateLabel: getProductStateLabel(p.state),
      stateSeverity: getProductStateSeverity(p.state),
      remainingDaysText: `${p.remainingDays} gün`,
      remainingDaysSeverity: this.getRemainingDaysSeverity(p.remainingDays),
    }))
  );

  ngOnInit(): void {
    // ✅ CLEAN: TableState.value() auto-converts null → undefined
    this.trashTable
      .connectSource((standardArgs) => {
        const f = this.trashTable.value();
        return this.api.getDeletedProducts(f.storeId, f.tenantName, ...standardArgs);
      })
      .withFilter(this.filterForm);
  }

  restoreProduct(product: DeletedProductDto): void {
    if (!product.canRestore) {
      this.messageHelper.error('Bu ürün geri yüklenemez', '30 günlük süre dolmuş.');
      return;
    }

    this.confirmationHelper.confirm(() => this.api.restoreProduct(product.id), {
      message: `${product.code} kodlu ürünü geri yüklemek istediğinize emin misiniz? Ürün aktif duruma getirilecektir.`,
      header: 'Ürün Geri Yükleme',
      severity: 'help',
      successMessage: `${product.code} başarıyla aktif duruma getirildi.`,
      messageHeader: 'Ürün Geri Yüklendi',
      onSuccess: () => this.trashTable.reload(),
    });
  }

  permanentDeleteProduct(product: DeletedProductDto): void {
    this.confirmationHelper.confirmDelete(() => this.api.permanentDeleteProduct(product.id), {
      message: `${product.code} kodlu ürünü kalıcı olarak silmek istediğinize emin misiniz? Bu işlem geri alınamaz!`,
      header: 'Kalıcı Silme Onayı',
      onSuccess: () => {
        this.messageHelper.success(
          `${product.code} başarıyla silindi.`,
          'Ürün kalıcı olarak silindi'
        );
        this.trashTable.reload();
      },
    });
  }

  private getRemainingDaysSeverity(remainingDays: number): 'success' | 'warn' | 'danger' {
    if (remainingDays > 15) return 'success';
    if (remainingDays > 7) return 'warn';
    return 'danger';
  }
}
