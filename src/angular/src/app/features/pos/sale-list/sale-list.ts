import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { form } from '@angular/forms/signals';
import { SalesService } from '@core/api/sales/sales.service';
import type {
  ExportSalesParams,
  GetSalesParams,
  SaleDocumentListItemDto,
  SaleDocumentStatus,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { InfiniteScroll, TableState } from '@core/ui';
import { SIGNAL_FORM } from '@shared/forms';
import { formatDay } from '@shared/utils/date-range';
import { EmptyState, ExportButton, InfiniteScrollFooter, PageHeader } from '@shared/ui';
import { balanceToneClass, SettlementPipe } from '@shared/valuables/settlement';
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
 *
 * <p><b>A document has no type.</b> Satış, alım and karma were a label derived from the lines, and it
 * drove nothing: no drawer movement, no ledger entry, no total. What it did do was call the counter's
 * commonest deal — hurda in, nakit out — "karma", because the cash the shop hands over is an item
 * like any other. The two totals beside the residual say which way the goods went, and they say it
 * from the document's own arithmetic rather than from a stored guess about it.</p>
 */
@Component({
  selector: 'app-sale-list',
  imports: [
    DatePipe,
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
    SettlementPipe,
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
        Status: f.status ?? undefined,
        From: formatDay(f.from),
        To: formatDay(f.to),
      }),
      fetch: (params) => this.api.getSales(params),
    });
  }

  /** Exactly what the filters select — the same criteria the list is reading. */
  protected readonly exportFn = () => {
    const f = this.criteria();

    return this.api.exportSales({
      Status: f.status ?? undefined,
      From: formatDay(f.from),
      To: formatDay(f.to),
    } satisfies ExportSalesParams);
  };

  /** A factory, not a computed: the stamp must be the moment of the click. */
  protected readonly exportFileName = (): string =>
    `${this.t('export.filePrefix.sales')}-${format(new Date(), 'yyyy-MM-dd_HH-mm')}.xlsx`;

  /**
   * Red when the customer owes, green when the shop does.
   *
   * The ledger's own rule, shared with the customer screens rather than restated here — a fiş and
   * the balance it produces cannot be drawn in two different colours.
   */
  protected readonly balanceTone = balanceToneClass;
}
