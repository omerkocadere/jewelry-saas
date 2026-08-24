import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { form } from '@angular/forms/signals';
import { SalesService } from '@core/api/sales/sales.service';
import type {
  ExportSalesParams,
  GetSalesParams,
  SaleDocumentKind,
  SaleDocumentListItemDto,
  SaleDocumentStatus,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { InfiniteScroll, TableState } from '@core/ui';
import { SIGNAL_FORM } from '@shared/forms';
import { EmptyState, ExportButton, InfiniteScrollFooter, PageHeader } from '@shared/ui';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { Select } from 'primeng/select';
import { Tag } from 'primeng/tag';
import { format } from 'date-fns';

/**
 * The fiş list, newest first.
 *
 * <p>Cards at every width, like the drawer screen and for the same reason: a fiş line is a document
 * number, a name, a date and two totals in different units. A table of that needs a column per unit
 * with nothing worth sorting in most of them.</p>
 *
 * <p>What a jeweler scans this list for is the residual — who still owes, and how much — so it is the
 * one figure given colour and size.</p>
 */
@Component({
  selector: 'app-sale-list',
  imports: [
    DatePipe,
    DecimalPipe,
    RouterLink,
    DatePicker,
    FloatLabel,
    Select,
    Tag,
    ExportButton,
    EmptyState,
    PageHeader,
    InfiniteScroll,
    InfiniteScrollFooter,
    SIGNAL_FORM,
  ],
  providers: [TableState],
  templateUrl: './sale-list.html',
})
export class SaleList {
  private readonly api = inject(SalesService);
  protected readonly sales = inject(TableState<SaleDocumentListItemDto>);
  protected readonly t = injectT();

  // A factory, not a constant: `clear` hands its result straight to the model, and a shared object
  // would let one screen's cleared filters alias the next one's.
  private static defaults() {
    return {
      kind: null as SaleDocumentKind | null,
      // Cancelled fişler are out by default. They are a correction, not business, and a list that
      // shows both by default reads as twice the day that happened.
      status: 'Completed' as SaleDocumentStatus | null,
      from: null as Date | null,
      to: null as Date | null,
    };
  }

  private readonly criteria = signal(SaleList.defaults());

  /** A filter form has no validators — the model *is* the criteria. */
  protected readonly filterForm = form(this.criteria);

  protected readonly kindOptions = computed(() =>
    (['Sale', 'Purchase', 'Mixed'] as const).map((value) => ({
      value,
      label: this.t(`sale.kind.${value}`),
    })),
  );

  protected readonly statusOptions = computed(() =>
    (['Completed', 'Cancelled'] as const).map((value) => ({
      value,
      label: this.t(`sale.status.${value}`),
    })),
  );

  constructor() {
    this.sales.withInfiniteScroll().connectSource({
      criteria: this.criteria,
      clear: () => this.criteria.set(SaleList.defaults()),
      params: (f, page): GetSalesParams => ({
        ...page,
        Kind: f.kind ?? undefined,
        Status: f.status ?? undefined,
        From: f.from?.toISOString(),
        To: f.to?.toISOString(),
      }),
      fetch: (params) => this.api.getSales(params),
    });
  }

  /** Exactly what the filters select — the same criteria the list is reading. */
  protected readonly exportFn = () => {
    const f = this.criteria();

    return this.api.exportSales({
      Kind: f.kind ?? undefined,
      Status: f.status ?? undefined,
      From: f.from?.toISOString(),
      To: f.to?.toISOString(),
    } satisfies ExportSalesParams);
  };

  /** A factory, not a computed: the stamp must be the moment of the click. */
  protected readonly exportFileName = (): string =>
    `${this.t('export.filePrefix.sales')}-${format(new Date(), 'yyyy-MM-dd_HH-mm')}.xlsx`;

  /** Red when the customer owes, green when the shop does — the ledger's own convention. */
  protected residualTone(amount: number): string {
    if (amount > 0) return 'text-accent-error';
    if (amount < 0) return 'text-accent-success';
    return 'text-muted-color';
  }
}
