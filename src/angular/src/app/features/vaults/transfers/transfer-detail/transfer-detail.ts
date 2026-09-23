import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, numberAttribute, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import type { VaultTransferDto } from '@core/api/models';
import { VaultTransfersService } from '@core/api/vault-transfers/vault-transfers.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { SessionStore } from '@core/state/session.store';
import { ConfirmDialogHelper, runBusy, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { FinePipe } from '@shared/money';
import { LoadError, PageHeader } from '@shared/ui';
import { ValuableNamer } from '@shared/valuables/valuable';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { Skeleton } from 'primeng/skeleton';
import { Tag } from 'primeng/tag';
import { lastValueFrom, type Observable } from 'rxjs';
import { transferSeverity } from '../transfer-status';

/**
 * One transfer, and whatever this user may do about it.
 *
 * <p>The buttons are decided from the same three facts the backend decides on — pending, assigned to
 * the receiving drawer, and not the person who started it — so a jeweler is never offered a button
 * that 403s. That mirroring is deliberate and it is <b>not</b> the security boundary: the endpoint's
 * own checks are, and hiding a control only keeps the screen honest.</p>
 */
@Component({
  selector: 'app-transfer-detail',
  imports: [ButtonDirective, DatePipe, FinePipe, LoadError, PageHeader, Skeleton, Tag, Card],
  templateUrl: './transfer-detail.html',
})
export class TransferDetail {
  private readonly api = inject(VaultTransfersService);
  private readonly vaults = inject(VaultsService);
  private readonly session = inject(SessionStore);
  private readonly toast = inject(ToastHelper);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly namer = inject(ValuableNamer);
  protected readonly t = injectT();

  /** From the route. `numberAttribute` because a route param arrives as a string. */
  readonly id = input.required({ transform: numberAttribute });

  // Toast suppressed: the template shows this failure inline, and without this the same failure
  // would hit the user twice. The options fetch below is NOT suppressed — it has no inline error
  // state, so the toast is its only report.
  private readonly resource = rxResource({
    params: () => ({ id: this.id() }),
    stream: ({ params }) => this.api.getTransfer(params.id, suppressErrors()),
  });

  // Names only. Fetched to answer one question — does this user work the receiving drawer — which
  // decides whether the review buttons appear at all.
  private readonly vaultOptions = rxResource({
    params: () => ({}),
    stream: () => this.vaults.getVaultOptions(),
  });

  /** Hoisted to a field: `valueOr` builds a computed, and calling it inside another rebuilds one. */
  private readonly vaultList = valueOr(this.vaultOptions, []);

  protected readonly transfer = valueOr<VaultTransferDto, undefined>(this.resource, undefined);

  protected readonly isLoading = this.resource.isLoading;
  protected readonly isError = computed(() => this.resource.status() === 'error');

  protected reload(): void {
    this.resource.reload();
  }

  protected readonly busy = signal(false);

  protected readonly severity = transferSeverity;

  /** Whether this user works the receiving drawer — the same question the review endpoint asks. */
  private readonly mayReceive = computed(() => {
    const transfer = this.transfer();
    if (!transfer) return false;
    if (this.session.isAnyAdmin()) return true;

    return this.vaultList().some((v) => v.id === transfer.targetVaultId && v.canWork);
  });

  private readonly isInitiator = computed(
    () => this.transfer()?.initiatedByUserId === (this.session.user()?.id ?? null),
  );

  protected readonly isPending = computed(() => this.transfer()?.status === 'Pending');

  /**
   * Whoever started a transfer cannot be the one who accepts it — that is the entire point of a mode
   * that asks for approval. Admins are exempt; they are who the rule protects.
   */
  protected readonly canReview = computed(
    () =>
      this.isPending() && this.mayReceive() && (!this.isInitiator() || this.session.isAnyAdmin()),
  );

  protected readonly canCancel = computed(
    () => this.isPending() && (this.isInitiator() || this.session.isAnyAdmin()),
  );

  /**
   * Accepting is not confirmed. It is the ordinary outcome — the value is already in transit and the
   * receiving side is saying it arrived — and a dialog in front of the common case teaches people to
   * tap through dialogs.
   */
  protected async approve(): Promise<void> {
    await this.run(
      () =>
        this.api.reviewTransfer(this.id(), {
          transferId: this.id(),
          decision: 'Approve',
          reviewNote: null,
        }),
      'vaultTransfer.approved',
    );
  }

  /** Refusing and taking back both send metal back the way it came, so both ask first. */
  protected reject(): void {
    this.confirm.confirmAction(
      () =>
        this.api.reviewTransfer(this.id(), {
          transferId: this.id(),
          decision: 'Reject',
          reviewNote: null,
        }),
      {
        header: this.t('vaultTransfer.reject'),
        message: this.t('vaultTransfer.confirmReject'),
        successMessage: this.t('vaultTransfer.rejected'),
        acceptLabel: this.t('vaultTransfer.reject'),
        acceptSeverity: 'danger',
        onSuccess: () => this.resource.reload(),
      },
    );
  }

  protected cancel(): void {
    this.confirm.confirmAction(
      () => this.api.cancelTransfer(this.id(), { transferId: this.id(), note: null }),
      {
        header: this.t('vaultTransfer.cancel'),
        message: this.t('vaultTransfer.confirmCancel'),
        successMessage: this.t('vaultTransfer.cancelled'),
        acceptLabel: this.t('vaultTransfer.cancel'),
        acceptSeverity: 'danger',
        onSuccess: () => this.resource.reload(),
      },
    );
  }

  private async run(call: () => Observable<unknown>, successKey: string): Promise<void> {
    await runBusy(
      this.busy,
      () => lastValueFrom(call()),
      () => {
        this.toast.success(this.t(successKey));
        this.resource.reload();
      },
    );
  }
}
