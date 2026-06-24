import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, computed, inject, input, model, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  API_BASE_URL,
  ReviewTransferRequestBody,
  TransferRequestDetailDto,
  TransferRequestsClient,
} from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { SessionStore, TransferAlertsStore } from '@core/state';
import { FileDownloadHelper, ToastHelper } from '@core/ui';
import { ProductDetail } from '@features/products/product-detail/product-detail';
import { format } from 'date-fns';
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
    DecimalPipe,
    TextareaModule,
    FormsModule,
    ImageModule,
    ProductDetail,
  ],
  templateUrl: './transfer-detail-dialog.html',
})
export class TransferDetailDialog {
  private readonly client = inject(TransferRequestsClient);
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(API_BASE_URL);
  private readonly fileDownload = inject(FileDownloadHelper);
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
  /** Guards the Excel export button against double-clicks while the download is in flight. */
  readonly exporting = signal(false);

  /**
   * Total gross weight (grams) of the transfer, derived from the loaded items so no extra
   * backend round-trip is needed. Items whose product has no gross weight contribute 0.
   */
  readonly totalGrossWeight = computed(() =>
    (this.detail()?.items ?? []).reduce((sum, i) => sum + (i.grossWeight ?? 0), 0),
  );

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

  /**
   * Downloads the transfer's products as an .xlsx file. Uses raw HttpClient (not the NSwag
   * client) because the response is a binary blob; mirrors the product-list export pattern.
   */
  exportExcel(): void {
    const d = this.detail();
    if (!d || this.exporting()) return;
    this.exporting.set(true);
    this.http
      .get(`${this.baseUrl}/api/TransferRequests/${d.id}/export`, {
        responseType: 'blob',
        withCredentials: true,
      })
      .pipe(finalize(() => this.exporting.set(false)))
      .subscribe({
        next: (blob) => {
          const name = `${this.t('export.filePrefix.transferItems')}-${format(new Date(), 'yyyy-MM-dd_HH-mm')}.xlsx`;
          this.fileDownload.saveAs(blob, name);
        },
      });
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
