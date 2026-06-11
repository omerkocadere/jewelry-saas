import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, model, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  ReviewTransferRequestBody,
  TransferRequestDetailDto,
  TransferRequestsClient,
} from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { SessionStore, TransferAlertsStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { ProductDetail } from '@features/products/product-detail/product-detail';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { ImageModule } from 'primeng/image';
import { TableModule } from 'primeng/table';
import { TextareaModule } from 'primeng/textarea';
import { Observable } from 'rxjs';
import { finalize } from 'rxjs/operators';

@Component({
  selector: 'app-transfer-detail-dialog',
  imports: [
    DialogModule,
    ButtonModule,
    TableModule,
    DatePipe,
    TextareaModule,
    FormsModule,
    ImageModule,
    ProductDetail,
  ],
  templateUrl: './transfer-detail-dialog.html',
})
export class TransferDetailDialog {
  private readonly client = inject(TransferRequestsClient);
  private readonly toast = inject(ToastHelper);
  readonly sessionStore = inject(SessionStore);
  private readonly transferAlerts = inject(TransferAlertsStore);
  protected readonly t = injectT();

  readonly visible = model<boolean>(false);
  readonly detail = input<TransferRequestDetailDto | null>(null);
  /** Emitted after approve/reject/cancel succeeds so the parent can refresh the list. */
  readonly reviewed = output<void>();

  readonly reviewNote = signal('');
  readonly inProgress = signal(false);

  /** Non-null = product detail drawer is open for that product id. */
  readonly selectedProductId = signal<number | null>(null);

  /** True when the current user is the one who created this request. Compared by user ID — far more reliable than full-name string matching. */
  private readonly isOwnRequest = computed(() => {
    const d = this.detail();
    return !!d && d.requestedByUserId === this.sessionStore.user()?.id;
  });

  /** Only the original requester may cancel their own pending request — no role can cancel another's. */
  readonly canCancel = computed(() => {
    if (this.detail()?.status !== 'Pending') return false;
    return this.isOwnRequest();
  });

  /**
   * Who may approve/reject this pending request.
   * TenantAdmin can review any request, including their own. Other roles cannot review
   * their own request — they must cancel it instead. StockOfficers are limited to requests
   * targeting their own store.
   */
  readonly canReview = computed(() => {
    const d = this.detail();
    if (d?.status !== 'Pending') return false;
    if (this.sessionStore.isTenantAdmin()) return true;
    if (this.isOwnRequest()) return false;
    if (this.sessionStore.isStockOfficer()) return d.targetStoreId === this.sessionStore.storeId();
    return false;
  });

  approve(): void {
    this.review(
      (id, body) => this.client.approveTransferRequest(id, body),
      'transferRequest.approveSuccess',
    );
  }

  reject(): void {
    this.review((id, body) => this.client.rejectTransferRequest(id, body));
  }

  cancel(): void {
    const d = this.detail();
    if (!d) return;
    this.inProgress.set(true);
    this.client
      .cancelTransferRequest(d.id)
      .pipe(finalize(() => this.inProgress.set(false)))
      .subscribe({
        next: () => {
          this.toast.success(this.t('transferRequest.cancelSuccess'));
          this.transferAlerts.refresh();
          this.reviewed.emit();
          this.visible.set(false);
        },
      });
  }

  private review(
    action: (id: number, body: ReviewTransferRequestBody) => Observable<void>,
    successKey?: string,
  ): void {
    const d = this.detail();
    if (!d) return;
    this.inProgress.set(true);
    const body: ReviewTransferRequestBody = { reviewNote: this.reviewNote() || null };
    action(d.id, body)
      .pipe(finalize(() => this.inProgress.set(false)))
      .subscribe({
        next: () => {
          if (successKey) this.toast.success(this.t(successKey));
          this.reviewNote.set('');
          this.transferAlerts.refresh();
          this.reviewed.emit();
          this.visible.set(false);
        },
      });
  }
}
