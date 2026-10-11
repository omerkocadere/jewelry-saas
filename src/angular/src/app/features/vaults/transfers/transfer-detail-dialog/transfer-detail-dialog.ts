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
import type { VaultTransferDto } from '@core/api/models';
import { VaultTransfersService } from '@core/api/vault-transfers/vault-transfers.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { TransferAlertsStore } from '@core/state';
import { ConfirmDialogHelper, runBusy, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { FinePipe } from '@shared/money';
import { AppDialog, LoadError, UserName } from '@shared/ui';
import { ValuableNamer } from '@shared/valuables/valuable';
import { ButtonDirective } from 'primeng/button';
import { Skeleton } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { Textarea } from 'primeng/textarea';
import { lastValueFrom } from 'rxjs';
import { transferSeverity } from '../transfer-status';

/**
 * One kasa transfer request, and whatever this user may do about it — the product transfer's detail
 * dialog, for valuables.
 *
 * <p><b>The buttons are the server's to decide.</b> A transfer arrives saying whether this user may
 * review it and whether they may cancel it, worked out by the rule its commands enforce — pending,
 * works the receiving drawer (or is an admin), and is not the person who started it. The dialog used
 * to put those three facts together itself, from the session and a list of drawers, and a rule kept
 * in two places is a button that 403s the day one of them moves. Showing them is still <b>not</b> the
 * security boundary: the endpoint's own checks are, and hiding a control only keeps the screen
 * honest.</p>
 *
 * <p>Refusing and cancelling both send the value back the way it came, so both ask first. Approving
 * does not: it is the ordinary outcome — the value is already in transit and the receiving side is
 * saying it arrived — and a dialog in front of the common case teaches people to tap through dialogs.</p>
 */
@Component({
  selector: 'app-vault-transfer-detail-dialog',
  imports: [
    AppDialog,
    ButtonDirective,
    DatePipe,
    FinePipe,
    FormsModule,
    LoadError,
    Skeleton,
    TableModule,
    Tag,
    Textarea,
    UserName,
  ],
  templateUrl: './transfer-detail-dialog.html',
})
export class VaultTransferDetailDialog {
  private readonly api = inject(VaultTransfersService);
  private readonly toast = inject(ToastHelper);
  private readonly confirm = inject(ConfirmDialogHelper);
  private readonly transferAlerts = inject(TransferAlertsStore);
  protected readonly namer = inject(ValuableNamer);
  protected readonly t = injectT();

  readonly visible = model<boolean>(false);
  readonly transferId = input<number | null>(null);

  /** Emitted once a decision has landed, so the list behind can show the fresh status. */
  readonly reviewed = output<void>();

  /**
   * The dialog fetches its own detail, like every other dialog opened on a row id. Closing drops the
   * params, so the resource goes idle and forgets what it held: nothing stale can be on screen, and
   * reopening the same row is a real parameter change rather than a no-op that would need `reload()`.
   *
   * Toast suppressed: the dialog shows this failure inline, and without it the same failure would hit
   * the user twice.
   */
  private readonly resource = rxResource({
    params: () => (this.visible() ? (this.transferId() ?? undefined) : undefined),
    stream: ({ params: id }) => this.api.getTransfer(id, suppressErrors()),
  });

  protected readonly detail = valueOr<VaultTransferDto, null>(this.resource, null);

  /** Tells "never coming" from "not here yet" — without it a failure would sit under the skeleton. */
  protected readonly failed = computed(() => this.resource.error() !== undefined);

  protected reload(): void {
    this.resource.reload();
  }

  /**
   * The note belongs to one opening: the dialog outlives its rows, so a note typed on a transfer and
   * left undecided would otherwise be waiting in the box of the next one, and go out with its decision.
   */
  protected readonly reviewNote = linkedSignal({ source: this.visible, computation: () => '' });
  protected readonly inProgress = signal(false);

  protected readonly severity = transferSeverity;

  /**
   * Whether this user may accept or refuse the transfer, and whether they may call it back — the
   * server's two answers, read off the transfer itself. False until it lands, so the footer is empty
   * under the skeleton.
   */
  protected readonly canReview = computed(() => this.detail()?.canReview ?? false);

  protected readonly canCancel = computed(() => this.detail()?.canCancel ?? false);

  protected async approve(): Promise<void> {
    const detail = this.detail();
    if (!detail || this.inProgress()) return;

    await runBusy(
      this.inProgress,
      () =>
        lastValueFrom(
          this.api.reviewTransfer(detail.id, {
            transferId: detail.id,
            decision: 'Approve',
            reviewNote: this.reviewNote().trim() || null,
          }),
        ),
      () => {
        this.toast.success(this.t('vaultTransfer.approved'));
        this.finish();
      },
    );
  }

  protected reject(): void {
    const detail = this.detail();
    if (!detail) return;

    this.confirm.confirmAction(
      () =>
        this.api.reviewTransfer(detail.id, {
          transferId: detail.id,
          decision: 'Reject',
          reviewNote: this.reviewNote().trim() || null,
        }),
      {
        header: this.t('vaultTransfer.reject'),
        message: this.t('vaultTransfer.confirmReject'),
        successMessage: this.t('vaultTransfer.rejected'),
        acceptLabel: this.t('vaultTransfer.reject'),
        acceptSeverity: 'danger',
        onSuccess: () => this.finish(),
      },
    );
  }

  protected cancel(): void {
    const detail = this.detail();
    if (!detail) return;

    this.confirm.confirmCancel(
      () => this.api.cancelTransfer(detail.id, { transferId: detail.id, note: null }),
      {
        header: this.t('vaultTransfer.cancel'),
        message: this.t('vaultTransfer.confirmCancel'),
        successMessage: this.t('vaultTransfer.cancelled'),
        acceptLabel: this.t('vaultTransfer.cancel'),
        onSuccess: () => this.finish(),
      },
    );
  }

  /** A decision landed: the badge and the list behind are told, and the dialog closes. */
  private finish(): void {
    this.transferAlerts.refreshVaults();
    this.reviewed.emit();
    this.visible.set(false);
  }
}
