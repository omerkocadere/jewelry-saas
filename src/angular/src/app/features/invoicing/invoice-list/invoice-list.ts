import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { form } from '@angular/forms/signals';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import type {
  GetInvoicesParams,
  InvoiceListItemDto,
  InvoiceSourceKind,
  InvoiceStatus,
} from '@core/api/models';
import { InvoicingService } from '@core/api/invoicing/invoicing.service';
import { injectT } from '@core/i18n';
import { NavigationStore, SessionStore } from '@core/state';
import { InfiniteScroll, TableState, TableStateDirective } from '@core/ui';
import { SIGNAL_FORM } from '@shared/forms';
import { invoiceTag, type InvoiceTag } from '@shared/invoicing/invoice-labels';
import { EmptyState, FilterPanel, InfiniteScrollFooter, PageHeader } from '@shared/ui';
import { datePresetOptions, rangeOf, type DatePreset } from '@shared/utils/date-presets';
import { formatDay } from '@shared/utils/date-range';
import { Card } from 'primeng/card';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';

/** The list's own extra window: not a period, and so not a member of {@link DatePreset}. */
type InvoicePreset = DatePreset | 'all';

/** An invoice with what its row leads with, worked out once per fetch. */
interface InvoiceRow {
  readonly invoice: InvoiceListItemDto;
  readonly tag: InvoiceTag | null;
  readonly sourceLabel: string;
}

/**
 * Faturalar — every invoice the shop's counter and online orders have drawn, newest first. The owner's
 * list: it carries what was invoiced and how far each has come, and the sale it is for is one tap away
 * (a fiş opens the fiş, an order opens its drawer), which is where the invoice itself is read, issued
 * again and downloaded.
 *
 * <p>Cards on a phone, a table on a desk — the viewport decides, like the fiş list. The period is the
 * list's tab and not a filter: out of {@link criteria}, so a tap asks at once and "clear" leaves it.</p>
 */
@Component({
  selector: 'app-invoice-list',
  imports: [
    CurrencyPipe,
    DatePipe,
    Card,
    DatePicker,
    EmptyState,
    FilterPanel,
    FloatLabel,
    FormsModule,
    InfiniteScroll,
    InfiniteScrollFooter,
    PageHeader,
    Select,
    SelectButton,
    TableModule,
    TableStateDirective,
    Tag,
    SIGNAL_FORM,
  ],
  providers: [TableState],
  templateUrl: './invoice-list.html',
})
export class InvoiceList {
  private readonly api = inject(InvoicingService);
  private readonly router = inject(Router);
  private readonly session = inject(SessionStore);
  protected readonly nav = inject(NavigationStore);
  protected readonly invoices = inject(TableState<InvoiceListItemDto>);
  protected readonly t = injectT();

  // A factory, not a constant: `clear` hands its result straight to the model.
  private static defaults() {
    return {
      status: null as InvoiceStatus | null,
      source: null as InvoiceSourceKind | null,
      from: null as Date | null,
      to: null as Date | null,
    };
  }

  private readonly criteria = signal(InvoiceList.defaults());

  /** Every invoice, not today's: the list is where an owner goes to find one, and the history stays in reach. */
  protected readonly preset = signal<InvoicePreset>('all');

  protected readonly filterForm = form(this.criteria);

  protected readonly presetOptions = computed(() =>
    datePresetOptions(['all', 'today', 'week', 'month', 'custom'] as const, this.t),
  );

  protected readonly isCustom = computed(() => this.preset() === 'custom');

  protected readonly statusOptions = computed(() =>
    (['Issued', 'Sent', 'Pending', 'Failed', 'Unissuable', 'InvoicedElsewhere'] as const).map(
      (value) => ({
        value,
        label: this.t(`invoicing.status.${value}`),
      }),
    ),
  );

  /** Asked only of a shop that sells both ways: one with a single channel has nothing to tell apart. */
  protected readonly choosesSource = computed(
    () => this.session.canUseModule('Core') && this.session.canUseModule('Marketplace'),
  );

  protected readonly sourceOptions = computed(() =>
    (['SaleDocument', 'ChannelOrder'] as const).map((value) => ({
      value,
      label: this.t(`invoices.source.${value}`),
    })),
  );

  private static window(
    preset: InvoicePreset,
    from: Date | null | undefined,
    to: Date | null | undefined,
  ): { From?: string; To?: string } {
    if (preset === 'all') return {};
    if (preset === 'custom') return { From: formatDay(from), To: formatDay(to) };

    const today = new Date();
    const range = rangeOf(preset, today, { from: from ?? today, to: to ?? today });

    return { From: formatDay(range.from), To: formatDay(range.to) };
  }

  constructor() {
    // Accumulate only on the phone: the cards scroll, the desk table pages.
    this.invoices
      .withInfiniteScroll(() => this.nav.isMobile())
      .connectSource({
        criteria: this.criteria,
        clear: () => this.criteria.set(InvoiceList.defaults()),
        params: (f, page): GetInvoicesParams => ({
          ...page,
          Status: f.status ?? undefined,
          Source: f.source ?? undefined,
          ...InvoiceList.window(this.preset(), f.from, f.to),
        }),
        fetch: (params) => this.api.getInvoices(params),
      });
  }

  protected readonly rows = computed<InvoiceRow[]>(() =>
    this.invoices.visibleItems().map((invoice) => ({
      invoice,
      tag: invoiceTag(invoice, this.t),
      sourceLabel: this.t(`invoices.source.${invoice.source}`),
    })),
  );

  /** A fiş opens on its own screen; an online order opens in its drawer on the order list. */
  protected open({ invoice }: InvoiceRow): void {
    if (invoice.saleDocumentId !== null && invoice.saleDocumentId !== undefined) {
      void this.router.navigate(['/sales', invoice.saleDocumentId]);
    } else {
      void this.router.navigate(['/marketplace/ikas'], {
        queryParams: { order: invoice.externalOrderId },
      });
    }
  }
}
