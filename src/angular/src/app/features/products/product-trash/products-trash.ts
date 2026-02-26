import { CommonModule } from '@angular/common';
import { Component, computed, inject, OnInit } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { ProductsClient, DeletedProductDto } from '@core/api/api-client';
import { LookupDataService } from '@core/data/lookup-data.service';
import { ConfirmDialogHelper } from '@core/services/confirm-dialog.helper';
import { ToastHelper } from '@core/services/toast.helper';
import { SessionStore } from '@core/state';
import { TableState } from '@core/ui';
import { TableStateDirective } from '@core/ui/table-state.directive';
import { PrimeNGTagSeverity } from '@shared/types/primeng.types';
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
import { ToastModule } from 'primeng/toast';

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
    PageHeaderComponent,
    TableStateDirective,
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

  readonly filterForm = this.fb.group({
    searchTerm: [null],
    storeId: [null as number | null],
    tenantName: [null as string | null],
  });

  readonly displayItems = computed(() =>
    this.trashTable.items().map((p) => ({
      ...p,
      remainingDaysText: `${p.remainingDays} gün`,
      remainingDaysSeverity: this.getRemainingDaysSeverity(p.remainingDays),
    })),
  );

  readonly gridCount = computed(() =>
    this.sessionStore.isSuperAdmin()
      ? Object.keys(this.filterForm.controls).length + 1
      : Object.keys(this.filterForm.controls).length,
  );

  ngOnInit(): void {
    this.trashTable.withFilter(this.filterForm).connectSource((f, args) => {
      return this.api.getDeletedProducts(f.storeId, f.tenantName, ...args);
    });
  }

  backToProducts(): void {
    void this.router.navigate(['/products']);
  }

  restoreProduct(product: DeletedProductDto): void {
    if (!product.canRestore) {
      this.messageHelper.error('Bu ürün geri yüklenemez', '30 günlük süre dolmuş.');
      return;
    }

    this.confirmationHelper.confirmAction(() => this.api.restoreProduct(product.id), {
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
          'Ürün kalıcı olarak silindi',
        );
        this.trashTable.reload();
      },
    });
  }

  private getRemainingDaysSeverity(remainingDays: number): PrimeNGTagSeverity {
    if (remainingDays > 15) return 'success';
    if (remainingDays > 7) return 'warn';
    return 'danger';
  }
}
