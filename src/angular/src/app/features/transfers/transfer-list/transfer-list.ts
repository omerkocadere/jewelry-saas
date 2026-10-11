import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { form } from '@angular/forms/signals';
import type {
  GetTransferRequestsParams,
  TransferRequestStatus,
  TransferRequestSummaryDto,
} from '@core/api/models';
import { TransferRequestsService } from '@core/api/transfer-requests/transfer-requests.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { TableState, TableStateDirective } from '@core/ui';
import { SIGNAL_FORM } from '@shared/forms';
import { GramPipe } from '@shared/money';
import { openOnQueryParam } from '@shared/routing/open-on-query-param';
import { EmptyState, FilterPanel, PageHeader, UserFilter, UserName } from '@shared/ui';
import { completeRangeOnly, formatRange, type DateRange } from '@shared/utils/date-range';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { DatePicker } from 'primeng/datepicker';
import { Select } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { TagSeverity } from 'primeng/types/tag';
import { TransferCreateDialog } from '../transfer-create-dialog/transfer-create-dialog';
import { TransferDetailDialog } from '../transfer-detail-dialog/transfer-detail-dialog';

/**
 * What the filter panel narrows the list by. Every field is "no filter" when null — or empty, for
 * the two people filters: `app-user-filter` holds a list of ids, and nobody picked is `[]`.
 */
interface TransferFilters {
  status: TransferRequestStatus | null;
  sourceStoreId: number | null;
  targetStoreId: number | null;
  createdAtRange: DateRange;
  requestedByUserIds: number[];
  reviewedByUserIds: number[];
}

// A factory, not a constant: `clear` hands its result straight to the model, and the two arrays
// must not be the ones the last clearing left there.
const noFilters = (): TransferFilters => ({
  status: null,
  sourceStoreId: null,
  targetStoreId: null,
  createdAtRange: null,
  requestedByUserIds: [],
  reviewedByUserIds: [],
});

/**
 * Every status, and the tag colour each one gets. One table so the filter dropdown and the column
 * cannot list different statuses — they were two hand-written lists before, and a fifth status added
 * on the backend would have appeared in neither.
 */
const STATUS_SEVERITY: Record<TransferRequestStatus, TagSeverity> = {
  Pending: 'warn',
  Approved: 'success',
  Rejected: 'danger',
  Cancelled: 'danger',
};

@Component({
  selector: 'app-transfer-list',
  imports: [
    DatePipe,
    GramPipe,
    TableModule,
    ButtonDirective,
    Tag,
    Select,
    DatePicker,
    Card,
    EmptyState,
    PageHeader,
    FilterPanel,
    TableStateDirective,
    TransferDetailDialog,
    TransferCreateDialog,
    UserFilter,
    UserName,
    SIGNAL_FORM,
  ],
  providers: [TableState],
  templateUrl: './transfer-list.html',
})
export class TransferList {
  private readonly client = inject(TransferRequestsService);
  protected readonly sessionStore = inject(SessionStore);
  protected readonly lookup = inject(LookupData);
  protected readonly table = inject(TableState<TransferRequestSummaryDto>);
  protected readonly t = injectT();

  private readonly filters = signal<TransferFilters>(noFilters());
  /** No schema: a filter cannot be invalid, so the form is here purely for `[formField]`. */
  protected readonly filterForm = form(this.filters);

  /**
   * What the table filters by. Identical to the model except that a half-picked date range reads as
   * unset — `p-datepicker` emits `[start, null]` after the first click, and without this the badge
   * count and the page reset would both fire on a range the user is still choosing.
   */
  private readonly criteria = computed<TransferFilters>(() => {
    const f = this.filters();
    return { ...f, createdAtRange: completeRangeOnly(f.createdAtRange) };
  });

  protected readonly statusOptions = computed(() =>
    Object.keys(STATUS_SEVERITY).map((value) => ({
      value: value as TransferRequestStatus,
      label: this.statusLabel(value as TransferRequestStatus),
    })),
  );

  // ── Dialog state ─────────────────────────────────────────────────
  /** Which row the detail dialog shows; the dialog fetches it itself. */
  protected readonly detailVisible = signal(false);
  protected readonly detailId = signal<number | null>(null);

  protected readonly showCreateTransferDialog = signal(false);

  constructor() {
    this.table.connectSource({
      criteria: this.criteria,
      clear: () => this.filters.set(noFilters()),
      params: (f, page): GetTransferRequestsParams => {
        const created = formatRange(f.createdAtRange);
        return {
          ...page,
          Status: f.status,
          SourceStoreId: f.sourceStoreId,
          TargetStoreId: f.targetStoreId,
          CreatedAfter: created?.after,
          CreatedBefore: created?.before,
          RequestedByUserIds: f.requestedByUserIds,
          ReviewedByUserIds: f.reviewedByUserIds,
        };
      },
      fetch: (params) => this.client.getTransferRequests(params),
    });

    // Deep-link from the notification bell: /transfers?detail=<id> opens that request's dialog.
    openOnQueryParam('detail', (id) => this.openDetail(id));
  }

  /** A row's tap, and where a `?detail=` link ends up. */
  protected openDetail(id: number): void {
    this.detailId.set(id);
    this.detailVisible.set(true);
  }

  protected onReviewed(): void {
    // Approve/reject/cancel returns 204 (no reviewer data), so refetch the current
    // page to show the fresh status and reviewer columns from the server.
    this.table.refresh();
  }

  protected onTransferCreated(): void {
    this.table.reload();
  }

  protected statusSeverity(status: TransferRequestStatus): TagSeverity {
    return STATUS_SEVERITY[status];
  }

  protected statusLabel(status: TransferRequestStatus): string {
    return this.t(`transferRequest.status.${status}`);
  }
}
