import { DatePipe } from '@angular/common';
import {
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  model,
  output,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import type { ReviewTransferRequestBody, TransferRequestDetailDto } from '@core/api/models';
import { TransferRequestsService } from '@core/api/transfer-requests/transfer-requests.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { SessionStore, TransferAlertsStore } from '@core/state';
import { FileDownloadHelper, ToastHelper } from '@core/ui';
import { ProductDetail } from '@features/products/product-detail/product-detail';
import { GramPipe } from '@shared/money';
import {
  AppDialog,
  ExportButton,
  ImagePreview,
  LoadError,
  timestampedFileName,
  UserName,
} from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Skeleton } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { Textarea } from 'primeng/textarea';
import { lastValueFrom, type Observable } from 'rxjs';

@Component({
  selector: 'app-transfer-detail-dialog',
  imports: [
    AppDialog,
    ButtonDirective,
    DatePipe,
    ExportButton,
    FormsModule,
    GramPipe,
    ImagePreview,
    LoadError,
    ProductDetail,
    Skeleton,
    TableModule,
    Textarea,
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
  // Toast suppressed: the dialog shows a failure inline, and without this the same failure would
  // hit the user twice.
  private readonly resource = rxResource({
    params: () => (this.visible() ? (this.transferId() ?? undefined) : undefined),
    stream: ({ params: id }) => this.api.getTransferRequestDetail(id, suppressErrors()),
  });

  // `hasValue()` and not `?? null`: reading `value()` of an errored resource THROWS
  // (ResourceValueError), so an unguarded read would take the dialog down on exactly the failure
  // `failed()` below exists to report.
  protected readonly detail = computed<TransferRequestDetailDto | null>(() =>
    this.resource.hasValue() ? this.resource.value() : null,
  );
  /** Tells "never coming" from "not here yet" — without it a failure would sit under the skeleton. */
  protected readonly failed = computed(() => this.resource.error() !== undefined);

  protected reload(): void {
    this.resource.reload();
  }
  /** Emitted after approve/reject/cancel succeeds so the parent can refresh the list. */
  readonly reviewed = output<void>();

  /**
   * The note belongs to one opening: the dialog outlives its rows, so a note typed on a request and
   * left undecided would otherwise be waiting in the box of the next one, and go out with its decision.
   */
  protected readonly reviewNote = linkedSignal({ source: this.visible, computation: () => '' });
  protected readonly inProgress = signal(false);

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
   * cookie rides along via the global credentials interceptor. `ExportButton` owns the in-flight
   * lock, the row-count refusal and the save-to-disk.
   */
  protected readonly exportFn = (): Observable<Blob> =>
    this.api.exportTransferRequest(this.detail()!.id);

  protected readonly exportFileName = timestampedFileName(
    this.t('export.filePrefix.transferItems'),
  );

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
    this.transferAlerts.refreshProducts();
    this.reviewed.emit();
    this.visible.set(false);
  }
}
