import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormControl, FormGroup, FormsModule, ReactiveFormsModule } from '@angular/forms';
import {
  TransferRequestDetailDto,
  TransferRequestsClient,
  TransferRequestStatus,
  TransferRequestSummaryDto,
} from '@core/api/api-client';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { TableState, TableStateDirective } from '@core/ui';
import { DateRangeBinding } from '@core/utils/date-range-binding';
import { ProductMoveDialog } from '@features/products/product-list/product-move-dialog/product-move-dialog';
import { FilterPanel, PageHeader } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { DatePickerModule } from 'primeng/datepicker';
import { MultiSelectModule } from 'primeng/multiselect';
import { SelectModule } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { Tag, TagModule } from 'primeng/tag';
import { TooltipModule } from 'primeng/tooltip';
import { finalize } from 'rxjs';
import { TransferDetailDialog } from '../transfer-detail-dialog/transfer-detail-dialog';

@Component({
  selector: 'app-transfer-list',
  imports: [
    DatePipe,
    ReactiveFormsModule,
    FormsModule,
    TableModule,
    ButtonModule,
    TagModule,
    SelectModule,
    DatePickerModule,
    TooltipModule,
    Card,
    PageHeader,
    FilterPanel,
    TableStateDirective,
    TransferDetailDialog,
    ProductMoveDialog,
    MultiSelectModule,
  ],
  providers: [TableState],
  templateUrl: './transfer-list.html',
})
export class TransferList {
  private readonly client = inject(TransferRequestsClient);
  readonly sessionStore = inject(SessionStore);
  readonly lookupService = inject(LookupData);
  readonly table = inject(TableState<TransferRequestSummaryDto>);
  protected readonly t = injectT();

  readonly filterForm = new FormGroup({
    status: new FormControl<TransferRequestStatus | null>(null),
    sourceStoreId: new FormControl<number | null>(null),
    targetStoreId: new FormControl<number | null>(null),
    createdAtRange: new FormControl<Date[] | null>(null),
    requestedByUserIds: new FormControl<number[] | null>(null),
    reviewedByUserIds: new FormControl<number[] | null>(null),
  });

  readonly createdAtRange = new DateRangeBinding(this.filterForm.controls.createdAtRange);

  readonly statusOptions: { label: string; value: TransferRequestStatus }[] = [
    { label: this.t('transferRequest.status.Pending'), value: 'Pending' },
    { label: this.t('transferRequest.status.Approved'), value: 'Approved' },
    { label: this.t('transferRequest.status.Rejected'), value: 'Rejected' },
    { label: this.t('transferRequest.status.Cancelled'), value: 'Cancelled' },
  ];

  // ── Dialog state ─────────────────────────────────────────────────
  readonly detailVisible = signal(false);
  readonly selectedDetail = signal<TransferRequestDetailDto | null>(null);
  readonly detailLoading = signal(false);
  readonly showCreateTransferDialog = signal(false);

  constructor() {
    this.table.withFilter(this.filterForm).connectSource((f, args) => {
      const created = DateRangeBinding.formatPair(f.createdAtRange);
      return this.client.getTransferRequests(
        f.status ?? undefined,
        f.sourceStoreId ?? undefined,
        f.targetStoreId ?? undefined,
        created?.after,
        created?.before,
        f.requestedByUserIds ?? undefined,
        f.reviewedByUserIds ?? undefined,
        ...args,
      );
    });
  }

  openDetail(id: number): void {
    this.detailLoading.set(true);
    this.client.getTransferRequestDetail(id).pipe(
      finalize(() => this.detailLoading.set(false)),
    ).subscribe({
      next: (detail) => {
        this.selectedDetail.set(detail);
        this.detailVisible.set(true);
      },
    });
  }

  onReviewed(): void {
    // Approve/reject/cancel returns 204 (no reviewer data), so refetch the current
    // page to show the fresh status and reviewer columns from the server.
    this.table.refresh();
  }

  onTransferCreated(): void {
    this.table.reload();
  }

  getStatusSeverity(status: TransferRequestStatus): Tag['severity'] {
    if (status === 'Approved') return 'success';
    if (status === 'Rejected' || status === 'Cancelled') return 'danger';
    return 'warn';
  }

  getStatusLabel(status: TransferRequestStatus): string {
    return this.t(`transferRequest.status.${status}`);
  }
}
