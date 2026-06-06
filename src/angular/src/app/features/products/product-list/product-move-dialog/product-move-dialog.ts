import { Component, computed, inject, input, linkedSignal, model, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { finalize } from 'rxjs';
import { ProductSummaryDto, TransferRequestsClient } from '@core/api/api-client';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { SelectModule } from 'primeng/select';
import { TextareaModule } from 'primeng/textarea';

@Component({
  selector: 'app-product-move-dialog',
  templateUrl: './product-move-dialog.html',
  imports: [FormsModule, DialogModule, ButtonModule, SelectModule, TextareaModule],
})
export class ProductMoveDialog {
  readonly visible = model<boolean>(false);
  readonly selectedProducts = input.required<ProductSummaryDto[]>();
  readonly moved = output<void>();

  private readonly transferClient = inject(TransferRequestsClient);
  private readonly toast = inject(ToastHelper);
  private readonly lookupService = inject(LookupData);
  protected readonly t = injectT();

  readonly targetStoreId = linkedSignal<boolean, number | null>({ source: this.visible, computation: () => null });
  readonly description = linkedSignal<boolean, string>({ source: this.visible, computation: () => '' });
  readonly inProgress = signal(false);

  readonly availableStores = computed(() => {
    const sourceStoreId = this.selectedProducts()[0]?.storeId;
    return this.lookupService.stores().filter((s) => s.id !== sourceStoreId);
  });

  submit(): void {
    const targetStoreId = this.targetStoreId();
    if (!targetStoreId) return;
    this.inProgress.set(true);
    this.transferClient
      .createTransferRequest({
        targetStoreId,
        productIds: this.selectedProducts().map((p) => p.id),
        description: this.description() || null,
      })
      .pipe(finalize(() => this.inProgress.set(false)))
      .subscribe(() => {
        this.toast.success(this.t('transferRequest.createSuccess'));
        this.visible.set(false);
        this.moved.emit();
      });
  }
}
