import { DatePipe } from '@angular/common';
import { Component, computed, ElementRef, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import { RouterLink } from '@angular/router';
import type {
  GetTransfersParams,
  VaultOptionDto,
  VaultTransferDto,
  VaultTransferStatus,
} from '@core/api/models';
import { VaultTransfersService } from '@core/api/vault-transfers/vault-transfers.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { NavigationStore, SessionStore, TransferAlertsStore } from '@core/state';
import { InfiniteScroll, TableState, TableStateDirective, ViewportFit } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import {
  EmptyState,
  FilterPanel,
  GuideDrawer,
  InfiniteScrollFooter,
  PageHeader,
  UserFilter,
  UserName,
} from '@shared/ui';
import { openOnQueryParam } from '@shared/routing/open-on-query-param';
import { completeRangeOnly, formatRange, type DateRange } from '@shared/utils/date-range';
import { labelledOptions } from '@shared/utils/labelled-options';
import { ValuableNamer } from '@shared/valuables/valuable';
import { vaultOptionLabel } from '@shared/valuables/vault-option';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { DatePicker } from 'primeng/datepicker';
import { Select } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { VaultTransferDetailDialog } from '../transfer-detail-dialog/transfer-detail-dialog';
import { TransferDialog } from '../transfer-dialog/transfer-dialog';
import { transferSeverity } from '../transfer-status';

/**
 * What the filter panel narrows the list by. Every field is "no filter" when null — or empty, for
 * the two people filters: `app-user-filter` holds a list of ids, and nobody picked is `[]`.
 */
interface TransferFilters {
  status: VaultTransferStatus | null;
  sourceVaultId: number | null;
  targetVaultId: number | null;
  occurredRange: DateRange;
  initiatedByUserIds: number[];
  reviewedByUserIds: number[];
}

// A factory, not a constant: `clear` hands its result straight to the model, and the two arrays
// must not be the ones the last clearing left there.
const noFilters = (): TransferFilters => ({
  status: null,
  sourceVaultId: null,
  targetVaultId: null,
  occurredRange: null,
  initiatedByUserIds: [],
  reviewedByUserIds: [],
});

/**
 * Kasa transfer requests touching the drawers this user works, newest first.
 *
 * <p>The product transfers screen's table on a desk and cards on a phone — the split the drawer
 * history makes — with the same filters: status, the two ends, a date range, who asked and who
 * decided. One row per transfer; each valuable is a line inside the Kıymetler and Miktar cells, the
 * same line in both. The list says no has figure — the dialog totals it. The server fixes the order
 * (newest first), so no column sorts.</p>
 *
 * <p>A row opens the transfer as a dialog, as a product transfer does, and so does
 * <code>?detail=&lt;id&gt;</code> — the notification bell's tap and a drawer history's link both arrive
 * that way, from any page.</p>
 *
 * <p>Opens on everything, like the product screen. What is waiting on this user is the menu's badge
 * and one filter away.</p>
 *
 * <p><b>The two people filters are a manager's.</b> Their options are the tenant's users, which only
 * a manager's session loads — a seller would be handed an empty box. A seller still sees who started
 * and who decided every row.</p>
 */
@Component({
  selector: 'app-transfer-list',
  imports: [
    ButtonDirective,
    Card,
    DatePicker,
    DatePipe,
    EmptyState,
    FilterPanel,
    GuideDrawer,
    InfiniteScroll,
    InfiniteScrollFooter,
    PageHeader,
    RouterLink,
    SIGNAL_FORM,
    Select,
    TableModule,
    TableStateDirective,
    Tag,
    VaultTransferDetailDialog,
    TransferDialog,
    UserFilter,
    UserName,
    ViewportFit,
  ],
  providers: [TableState],
  templateUrl: './transfer-list.html',
  host: { class: 'block' },
})
export class TransferList {
  /** The end of what the page draws: the table is fitted to the screen up to here ({@link ViewportFit}). */
  protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

  private readonly api = inject(VaultTransfersService);
  private readonly alerts = inject(TransferAlertsStore);
  protected readonly transfers = inject(TableState<VaultTransferDto>);
  protected readonly lookup = inject(LookupData);
  protected readonly session = inject(SessionStore);
  protected readonly nav = inject(NavigationStore);
  protected readonly namer = inject(ValuableNamer);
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
    return { ...f, occurredRange: completeRangeOnly(f.occurredRange) };
  });

  protected readonly statusOptions = computed(() =>
    labelledOptions(
      this.t,
      ['Pending', 'Approved', 'Rejected', 'Cancelled'] as const,
      'vaultTransfer.status',
    ),
  );

  /**
   * The transfer's own picker: every kasa and account this user may name, as either end. Both end
   * filters read it, so a seller can filter by the other store's kasa a transfer went to.
   *
   * <p><b>Read once, here, for the whole screen.</b> The new-transfer dialog is handed the same list
   * for its two ends rather than asking again every time it opens. Not suppressed: nothing on the
   * screen draws its failure, so the toast is its only report.</p>
   */
  private readonly vaultsResource = rxResource({
    stream: () => this.api.getTransferVaults(),
  });

  protected readonly allVaults = valueOr<VaultOptionDto[], VaultOptionDto[]>(
    this.vaultsResource,
    [],
  );

  protected readonly vaultOptions = computed(() =>
    this.allVaults().map((v) => ({ value: v.id, label: vaultOptionLabel(v) })),
  );

  protected readonly dialogVisible = signal(false);

  /** Which row the detail dialog shows; the dialog fetches it itself. */
  protected readonly detailVisible = signal(false);
  protected readonly detailId = signal<number | null>(null);

  protected readonly severity = transferSeverity;

  constructor() {
    // Accumulating on a phone, paged on a desk — the same split every other list in the app makes.
    this.transfers
      .withInfiniteScroll(() => this.nav.isMobile())
      .connectSource({
        criteria: this.criteria,
        clear: () => this.filters.set(noFilters()),
        params: (f, page): GetTransfersParams => {
          const range = formatRange(f.occurredRange);

          return {
            ...page,
            Status: f.status ?? undefined,
            SourceVaultId: f.sourceVaultId ?? undefined,
            TargetVaultId: f.targetVaultId ?? undefined,
            From: range?.after,
            To: range?.before,
            InitiatedByUserIds: f.initiatedByUserIds,
            ReviewedByUserIds: f.reviewedByUserIds,
          };
        },
        fetch: (params) => this.api.getTransfers(params),
      });

    // Deep link — the bell's tap, a drawer history's link: /my-vault/transfers?detail=<id>.
    openOnQueryParam('detail', (id) => this.openDetail(id));
  }

  /** A desk row's tap, and where a `?detail=` link — the phone card's own included — ends up. */
  protected openDetail(id: number): void {
    this.detailId.set(id);
    this.detailVisible.set(true);
  }

  /** A decision landed: show the fresh status and reviewer from the server. */
  protected onReviewed(): void {
    this.transfers.refresh();
  }

  protected onCreated(): void {
    this.transfers.reload();
    // An admin may accept what they started, so their own badge can move on their own request.
    this.alerts.refreshVaults();
  }
}
