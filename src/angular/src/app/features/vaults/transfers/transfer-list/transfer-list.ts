import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { form } from '@angular/forms/signals';
import { RouterLink } from '@angular/router';
import type { GetTransfersParams, VaultTransferDto, VaultTransferStatus } from '@core/api/models';
import { VaultTransfersService } from '@core/api/vault-transfers/vault-transfers.service';
import { injectT } from '@core/i18n';
import { InfiniteScroll, TableState } from '@core/ui';
import { SIGNAL_FORM } from '@shared/forms';
import { FineGramPipe } from '@shared/money';
import { EmptyState, GuideDrawer, InfiniteScrollFooter, PageHeader } from '@shared/ui';
import { ValuableNamer } from '@shared/valuables/valuable';
import { ButtonDirective } from 'primeng/button';
import { FloatLabel } from 'primeng/floatlabel';
import { Select } from 'primeng/select';
import { Tag } from 'primeng/tag';
import { TransferDialog } from '../transfer-dialog/transfer-dialog';
import { transferSeverity } from '../transfer-status';

/**
 * Transfers touching the drawers this user works, newest first.
 *
 * <p>Cards at every width, like the drawer and fiş lists: a transfer line is two drawer names, a
 * handful of unlike quantities and a status. A table of that needs a column per unit with nothing
 * worth sorting in most of them.</p>
 *
 * <p>The default filter is <b>pending</b>, not "everything". What brings a jeweler to this screen is
 * something waiting on their drawer; a list opening on three months of settled history buries it.</p>
 */
@Component({
  selector: 'app-transfer-list',
  imports: [
    ButtonDirective,
    DatePipe,
    EmptyState,
    FloatLabel,
    FineGramPipe,
    GuideDrawer,
    InfiniteScroll,
    InfiniteScrollFooter,
    PageHeader,
    RouterLink,
    SIGNAL_FORM,
    Select,
    Tag,
    TransferDialog,
  ],
  providers: [TableState],
  templateUrl: './transfer-list.html',
})
export class TransferList {
  private readonly api = inject(VaultTransfersService);
  protected readonly transfers = inject(TableState<VaultTransferDto>);
  protected readonly namer = inject(ValuableNamer);
  protected readonly t = injectT();

  // A factory, not a constant: `clear` hands its result straight to the model, and a shared object
  // would let one screen's cleared filters alias the next one's.
  private static defaults() {
    return { status: 'Pending' as VaultTransferStatus | null };
  }

  private readonly criteria = signal(TransferList.defaults());

  /** A filter form has no validators — the model *is* the criteria. */
  protected readonly filterForm = form(this.criteria);

  protected readonly statusOptions = computed(() =>
    (['Pending', 'Approved', 'Rejected', 'Cancelled'] as const).map((value) => ({
      value,
      label: this.t(`vaultTransfer.status.${value}`),
    })),
  );

  protected readonly dialogVisible = signal(false);

  protected readonly severity = transferSeverity;

  constructor() {
    this.transfers.withInfiniteScroll().connectSource({
      criteria: this.criteria,
      clear: () => this.criteria.set(TransferList.defaults()),
      params: (f, page): GetTransfersParams => ({ ...page, Status: f.status ?? undefined }),
      fetch: (params) => this.api.getTransfers(params),
    });
  }

  protected onCreated(): void {
    this.transfers.reload();
  }
}
