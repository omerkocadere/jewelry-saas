import { Component, DestroyRef, inject, input, model, output, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ProductsClient, ProductSummaryDto } from '@core/api/api-client';
import { LookupDataService } from '@core/data/lookup-data.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/services/toast.helper';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { SelectModule } from 'primeng/select';
import { filter } from 'rxjs';

@Component({
  selector: 'app-product-move-dialog',
  templateUrl: './product-move-dialog.html',
  imports: [FormsModule, DialogModule, ButtonModule, SelectModule],
})
export class ProductMoveDialog {
  readonly visible = model<boolean>(false);
  readonly selectedProducts = input.required<ProductSummaryDto[]>();
  readonly moved = output<void>();

  private readonly api = inject(ProductsClient);
  private readonly toastHelper = inject(ToastHelper);
  private readonly destroyRef = inject(DestroyRef);
  readonly lookupService = inject(LookupDataService);
  protected readonly t = injectT();

  readonly targetStoreId = signal<number | null>(null);
  readonly inProgress = signal(false);

  constructor() {
    toObservable(this.visible)
      .pipe(filter(Boolean), takeUntilDestroyed())
      .subscribe(() => this.targetStoreId.set(null));
  }

  move(): void {
    const storeId = this.targetStoreId();
    const selected = this.selectedProducts();
    if (!storeId || !selected.length) return;

    this.inProgress.set(true);
    this.api
      .bulkMoveProductsToStore({ productIds: selected.map((p) => p.id), targetStoreId: storeId })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => {
          this.toastHelper.success(this.t('productList.moveSuccess', { count: result.movedCount }));
          this.visible.set(false);
          this.moved.emit();
          this.inProgress.set(false);
        },
        error: () => this.inProgress.set(false),
      });
  }
}
