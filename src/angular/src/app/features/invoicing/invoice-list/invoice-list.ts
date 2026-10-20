import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, linkedSignal, signal } from '@angular/core';
import { form } from '@angular/forms/signals';
import { Router } from '@angular/router';
import type {
  GetInvoicesParams,
  InvoiceKind,
  InvoiceListItemDto,
  InvoiceSourceKind,
  InvoiceStatus,
} from '@core/api/models';
import { InvoicingService } from '@core/api/invoicing/invoicing.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { NavigationStore, SessionStore } from '@core/state';
import { InfiniteScroll, TableState, TableStateDirective } from '@core/ui';
import { SIGNAL_FORM } from '@shared/forms';
import { invoiceKindText, invoiceTag, type InvoiceTag } from '@shared/invoicing/invoice-labels';
import { SettlementPipe } from '@shared/money';
import { EmptyState, FilterPanel, InfiniteScrollFooter, LoadError, PageHeader } from '@shared/ui';
import { datePresetOptions, presetWindow, type ListPreset } from '@shared/utils/date-presets';
import { labelledOptions } from '@shared/utils/labelled-options';
import { Card } from 'primeng/card';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { IconField } from 'primeng/iconfield';
import { InputIcon } from 'primeng/inputicon';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { IkasOrderDrawer } from '../../marketplace/ikas/ikas-order-drawer/ikas-order-drawer';

/** An invoice with what its row leads with, worked out once per fetch. */
interface InvoiceRow {
  readonly invoice: InvoiceListItemDto;
  readonly tag: InvoiceTag | null;
  /** e-Arşiv or e-Fatura; null for a sale never sent from here, which has no kind to name. */
  readonly kind: string | null;
  readonly sourceLabel: string;
}

/**
 * Faturalar — every invoice the shop's counter and online orders have drawn, newest first. The owner's
 * list: it carries what was invoiced and how far each has come, and the sale it is for is one tap away
 * (a fiş opens the fiş, an order opens its drawer over this list), which is where the invoice itself is
 * read, issued again and downloaded.
 *
 * <p>Cards on a phone, a table on a desk — the viewport decides, like the fiş list. The period is the
 * list's tab and not a filter: out of {@link criteria}, so a tap asks at once and "clear" leaves it.</p>
 *
 * <p>The number search and the kind sit in the panel's header, in reach while it is folded: they are
 * what an owner looking for one invoice reaches for first. The rest opens with the panel.</p>
 */
@Component({
  selector: 'app-invoice-list',
  imports: [
    DatePipe,
    Card,
    DatePicker,
    EmptyState,
    FilterPanel,
    FloatLabel,
    IconField,
    IkasOrderDrawer,
    InfiniteScroll,
    InfiniteScrollFooter,
    InputIcon,
    InputText,
    LoadError,
    PageHeader,
    Select,
    SelectButton,
    SettlementPipe,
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
      /** The end of the invoice's number — its last digits are enough (InvoiceNumberSearch on the server). */
      search: '',
      status: null as InvoiceStatus | null,
      source: null as InvoiceSourceKind | null,
      kind: null as InvoiceKind | null,
      from: null as Date | null,
      to: null as Date | null,
    };
  }

  private readonly criteria = signal(InvoiceList.defaults());

  /** Every invoice, not today's: the list is where an owner goes to find one, and the history stays in reach. */
  private readonly preset = signal<ListPreset>('all');

  /**
   * The period's own Signal Form, rather than an `ngModel`: the picker sits inside the filter
   * `<form>`, and `FormsModule` would attach its own `NgForm` to that element beside `FormRoot`.
   */
  protected readonly presetForm = form(this.preset);

  protected readonly filterForm = form(this.criteria);

  protected readonly presetOptions = computed(() =>
    datePresetOptions(['all', 'today', 'week', 'month', 'custom'] as const, this.t),
  );

  protected readonly isCustom = computed(() => this.preset() === 'custom');

  /**
   * "Kesildi" once: `Sent` and `Issued` read alike, and choosing `Issued` lists both — the server refuses `Sent`
   * as a filter, so it is not offered.
   */
  protected readonly statusOptions = computed(() =>
    labelledOptions(
      this.t,
      ['Issued', 'Pending', 'Failed', 'Unissuable', 'Deferred', 'InvoicedElsewhere'] as const,
      'invoicing.status',
    ),
  );

  /** Asked only of a shop that sells both ways: one with a single channel has nothing to tell apart. */
  protected readonly choosesSource = computed(
    () => this.session.canUseModule('Core') && this.session.canUseModule('Marketplace'),
  );

  protected readonly sourceOptions = computed(() =>
    labelledOptions(this.t, ['SaleDocument', 'ChannelOrder'] as const, 'invoices.source'),
  );

  /** "Tümü" first, as null: the way back to both, since the header's picker has no clear button. */
  protected readonly kindOptions = computed(() => [
    { value: null, label: this.t('invoices.allKinds') },
    ...labelledOptions(this.t, ['EArchive', 'EInvoice'] as const, 'invoicing.kind'),
  ]);

  constructor() {
    // Accumulate only on the phone: the cards scroll, the desk table pages.
    this.invoices
      .withInfiniteScroll(() => this.nav.isMobile())
      .connectSource({
        criteria: this.criteria,
        clear: () => this.criteria.set(InvoiceList.defaults()),
        params: (f, page): GetInvoicesParams => ({
          ...page,
          SearchTerm: f.search,
          Status: f.status ?? undefined,
          Source: f.source ?? undefined,
          Kind: f.kind ?? undefined,
          ...presetWindow(this.preset(), f.from, f.to),
        }),
        // Suppressed because the template shows the failure inline with its retry — otherwise one
        // failed page reaches the user twice.
        fetch: (params) => this.api.getInvoices(params, suppressErrors()),
      });
  }

  protected readonly rows = computed<InvoiceRow[]>(() =>
    this.invoices.visibleItems().map((invoice) => ({
      invoice,
      tag: invoiceTag(invoice, this.t),
      kind: invoiceKindText(invoice, this.t),
      sourceLabel: this.t(`invoices.source.${invoice.source}`),
    })),
  );

  /**
   * `?order=` — an order to open as the page opens, bound by the router (`withComponentInputBinding`), as
   * on the order list.
   */
  readonly order = input<string>();

  /** The order open in its drawer — the linked one first, whatever is tapped after. */
  protected readonly openOrderId = linkedSignal<string | null>(() => this.order() ?? null);

  /**
   * A fiş opens on its own screen; an online order opens in its drawer, over this list. The drawer reads
   * from ikas only once an order is opened, so a shop without the Marketplace module never asks it.
   */
  protected open({ invoice }: InvoiceRow): void {
    if (invoice.saleDocumentId !== null && invoice.saleDocumentId !== undefined) {
      void this.router.navigate(['/sales', invoice.saleDocumentId]);
    } else {
      this.openOrderId.set(invoice.externalOrderId ?? null);
    }
  }

  /**
   * The drawer opened or closed. Closing drops `?order=` too, so following the same link again opens the
   * order again — a router input that does not change would leave the drawer shut.
   */
  protected drawerMoved(orderId: string | null): void {
    this.openOrderId.set(orderId);
    if (orderId === null && this.order()) {
      void this.router.navigate([], {
        queryParams: { order: null },
        queryParamsHandling: 'merge',
        replaceUrl: true,
      });
    }
  }
}
