import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { lastValueFrom, type Observable } from 'rxjs';
import { VaultTransfersService } from '@core/api/vault-transfers/vault-transfers.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import type { VaultTransferDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state/session.store';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';
import { Tag } from 'primeng/tag';
import { ValuableNamer } from '@shared/valuables/valuable';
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
  imports: [DatePipe, DecimalPipe, RouterLink, ButtonDirective, Message, Skeleton, Tag, PageHeader],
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

  /** From the route, via `withComponentInputBinding`. */
  readonly id = input.required<number, string>({ transform: (value: string) => Number(value) });

  private readonly resource = rxResource({
    params: () => ({ id: this.id() }),
    stream: ({ params }) => this.api.getTransfer(params.id),
  });

  // Names only. Fetched to answer one question — does this user work the receiving drawer — which
  // decides whether the review buttons appear at all.
  private readonly vaultOptions = rxResource({
    params: () => ({}),
    stream: () => this.vaults.getVaultOptions(),
  });

  protected readonly transfer = computed<VaultTransferDto | undefined>(() => this.resource.value());

  protected readonly isLoading = computed(() => this.resource.isLoading());
  protected readonly isError = computed(() => this.resource.status() === 'error');

  protected readonly busy = signal(false);

  protected readonly severity = transferSeverity;

  /** Whether this user works the receiving drawer — the same question the review endpoint asks. */
  private readonly mayReceive = computed(() => {
    const transfer = this.transfer();
    if (!transfer) return false;
    if (this.session.isAnyAdmin()) return true;

    return (this.vaultOptions.value() ?? []).some(
      (v) => v.id === transfer.targetVaultId && v.isAssigned,
    );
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

  /**
   * A command, so `lastValueFrom` and never a resource: a resource aborts its in-flight load when its
   * injection context dies, and a navigation mid-approval would cancel the write with the two drawers
   * left in a state nobody can see.
   */
  private async run(call: () => Observable<unknown>, successKey: string): Promise<void> {
    this.busy.set(true);

    try {
      await lastValueFrom(call());
      this.toast.success(this.t(successKey));
      this.resource.reload();
    } catch {
      // Swallowed on purpose: the error toast is the interceptor's job, and an unhandled rejection
      // out of a (click) handler reaches nothing that would show it.
    } finally {
      // Re-enabled on the failing path too, or a 409 — someone reviewed it first — leaves the screen
      // permanently disabled with no way back but a reload.
      this.busy.set(false);
    }
  }
}
