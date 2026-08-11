import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, model, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import type { ReviewTransferRequestBody, TransferRequestDetailDto } from '@core/api/models';
import { TransferRequestsService } from '@core/api/transfer-requests/transfer-requests.service';
import { injectT } from '@core/i18n';
import { SessionStore, TransferAlertsStore } from '@core/state';
import { FileDownloadHelper, ToastHelper } from '@core/ui';
import { ProductDetail } from '@features/products/product-detail/product-detail';
import { GramPipe } from '@shared/pipes/gram.pipe';
import { AppDialog, ImagePreview, UserName } from '@shared/ui';
import { format } from 'date-fns';
import { ButtonDirective } from 'primeng/button';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { Textarea } from 'primeng/textarea';
import { lastValueFrom, Observable } from 'rxjs';

@Component({
  selector: 'app-transfer-detail-dialog',
  imports: [
    AppDialog,
    ButtonDirective,
    TableModule,
    DatePipe,
    GramPipe,
    Textarea,
    FormsModule,
    ImagePreview,
    ProductDetail,
    Skeleton,
    Message,
    UserName,
  ],
  templateUrl: './transfer-detail-dialog.html',
})
export class TransferDetailDialog {
  private readonly api = inject(TransferRequestsService);
  private readonly fileDownload = inject(FileDownloadHelper);
  private readonly toast = inject(ToastHelper);
  private readonly sessionStore = inject(SessionStore);
  private readonly transferAlerts = inject(TransferAlertsStore);
  protected readonly t = injectT();

  readonly visible = model<boolean>(false);
  readonly transferId = input<number | null>(null);

  /**
   * The dialog fetches its own detail, like every other dialog opened on a row id.
   *
   * Closing drops the params, so the resource goes idle and forgets what it held: nothing stale can
   * be on screen, and reopening the same row is a real parameter change rather than a no-op that
   * would need `reload()`.
   */
  private readonly resource = rxResource({
    params: () => (this.visible() ? (this.transferId() ?? undefined) : undefined),
    stream: ({ params: id }) => this.api.getTransferRequestDetail(id),
  });

  // `hasValue()` and not `?? null`: reading `value()` of an errored resource THROWS
  // (ResourceValueError), so an unguarded read would take the dialog down on exactly the failure
  // `failed()` below exists to report.
  protected readonly detail = computed<TransferRequestDetailDto | null>(() =>
    this.resource.hasValue() ? this.resource.value() : null,
  );
  /** Tells "never coming" from "not here yet" — without it a failure would sit under the skeleton. */
  protected readonly failed = computed(() => this.resource.error() !== undefined);
  /** Emitted after approve/reject/cancel succeeds so the parent can refresh the list. */
  readonly reviewed = output<void>();

  protected readonly reviewNote = signal('');
  protected readonly inProgress = signal(false);
  /** Guards the Excel export button against double-clicks while the download is in flight. */
  protected readonly exporting = signal(false);

  /**
   * Total gross weight (grams) of the transfer, derived from the loaded items so no extra
   * backend round-trip is needed. Items whose product has no gross weight contribute 0.
   */
  protected readonly totalGrossWeight = computed(() =>
    (this.detail()?.items ?? []).reduce((sum, i) => sum + (i.grossWeight ?? 0), 0),
  );

  /** Non-null = product detail drawer is open for that product id. */
  protected readonly selectedProductId = signal<number | null>(null);

  /** True when the current user is the one who created this request. Compared by user ID — far more reliable than full-name string matching. */
  private readonly isOwnRequest = computed(() => {
    const d = this.detail();
    return !!d && d.requestedByUserId === this.sessionStore.user()?.id;
  });

  /** Only the original requester may cancel their own pending request — no role can cancel another's. */
  protected readonly canCancel = computed(() => {
    if (this.detail()?.status !== 'Pending') return false;
    return this.isOwnRequest();
  });

  /**
   * Who may approve/reject this pending request.
   * TenantAdmin can review any request, including their own. Other roles cannot review
   * their own request — they must cancel it instead. StockOfficers are limited to requests
   * targeting their own store.
   */
  protected readonly canReview = computed(() => {
    const d = this.detail();
    if (d?.status !== 'Pending') return false;
    if (this.sessionStore.isTenantAdmin()) return true;
    if (this.isOwnRequest()) return false;
    if (this.sessionStore.isStockOfficer()) return d.targetStoreId === this.sessionStore.storeId();
    return false;
  });

  protected approve(): Promise<void> {
    return this.review((id) => this.api.approveTransferRequest(id, this.note()), 'approveSuccess');
  }

  protected reject(): Promise<void> {
    return this.review((id) => this.api.rejectTransferRequest(id, this.note()), 'rejectSuccess');
  }

  /** Cancelling is a review outcome too — same POST-then-close shape, just without a note. */
  protected cancel(): Promise<void> {
    return this.review((id) => this.api.cancelTransferRequest(id), 'cancelSuccess');
  }

  private note(): ReviewTransferRequestBody {
    return { reviewNote: this.reviewNote() || null };
  }

  /**
   * Downloads the transfer's products as an .xlsx file. The generated method declares
   * `responseType: 'blob'`, so what arrives is a real `Blob` (`Stream` in the models); the auth
   * cookie rides along via the global credentials interceptor.
   */
  protected async exportExcel(): Promise<void> {
    const d = this.detail();
    if (!d || this.exporting()) return;

    this.exporting.set(true);
    try {
      const file = await lastValueFrom(this.api.exportTransferRequest(d.id));
      const stamp = format(new Date(), 'yyyy-MM-dd_HH-mm');
      this.fileDownload.saveAs(file, `${this.t('export.filePrefix.transferItems')}-${stamp}.xlsx`);
    } catch {
      // The global error interceptor owns the message for a failed export.
    } finally {
      this.exporting.set(false);
    }
  }

  /**
   * Approve, reject and cancel are one flow: lock the dialog, POST, then toast, refresh the
   * bell badge, tell the parent and close. Only the call and the message differ.
   *
   * A failure returns before any of that, leaving the dialog open with the user's note intact so
   * they can retry — the global error interceptor has already reported why it failed.
   */
  private async review(call: (id: number) => Observable<void>, key: string): Promise<void> {
    const d = this.detail();
    if (!d || this.inProgress()) return;

    this.inProgress.set(true);
    try {
      await lastValueFrom(call(d.id));
    } catch {
      return;
    } finally {
      this.inProgress.set(false);
    }

    this.toast.success(this.t(`transferRequest.${key}`));
    this.reviewNote.set('');
    this.transferAlerts.refresh();
    this.reviewed.emit();
    this.visible.set(false);
  }
}
