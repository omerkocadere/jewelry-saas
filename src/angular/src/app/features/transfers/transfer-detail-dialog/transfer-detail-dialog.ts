import { DatePipe } from '@angular/common';
import { Component, inject, input, model, output, signal } from '@angular/core';
import { Observable } from 'rxjs';
import { finalize } from 'rxjs/operators';
import { FormsModule } from '@angular/forms';
import {
  ReviewTransferRequestBody,
  TransferRequestDetailDto,
  TransferRequestStatus,
  TransferRequestsClient,
} from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { RouterLink } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { ImageModule } from 'primeng/image';
import { TableModule } from 'primeng/table';
import { Tag, TagModule } from 'primeng/tag';
import { TextareaModule } from 'primeng/textarea';

@Component({
  selector: 'app-transfer-detail-dialog',
  imports: [
    DialogModule,
    ButtonModule,
    TableModule,
    TagModule,
    DatePipe,
    TextareaModule,
    FormsModule,
    ImageModule,
    RouterLink,
  ],
  templateUrl: './transfer-detail-dialog.html',
})
export class TransferDetailDialog {
  private readonly client = inject(TransferRequestsClient);
  private readonly toast = inject(ToastHelper);
  readonly sessionStore = inject(SessionStore);
  protected readonly t = injectT();

  readonly visible = model<boolean>(false);
  readonly detail = input<TransferRequestDetailDto | null>(null);
  readonly reviewed = output<void>();

  readonly reviewNote = signal('');
  readonly inProgress = signal(false);

  canReview(): boolean {
    const d = this.detail();
    if (d?.status !== 'Pending') return false;
    if (this.sessionStore.isTenantAdmin()) return true;
    if (this.sessionStore.isStockOfficer()) return d.targetStoreId === this.sessionStore.storeId();
    return false;
  }

  getStatusSeverity(status: TransferRequestStatus): Tag['severity'] {
    if (status === 'Approved') return 'success';
    if (status === 'Rejected') return 'danger';
    return 'warn';
  }

  approve(): void {
    this.review((id, body) => this.client.approveTransferRequest(id, body), 'transferRequest.approveSuccess');
  }

  reject(): void {
    this.review((id, body) => this.client.rejectTransferRequest(id, body));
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
          this.visible.set(false);
          this.reviewed.emit();
          this.reviewNote.set('');
        },
      });
  }
}
