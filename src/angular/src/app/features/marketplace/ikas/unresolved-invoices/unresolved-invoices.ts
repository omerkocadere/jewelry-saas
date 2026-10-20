import { DatePipe } from '@angular/common';
import { Component, computed, inject, output } from '@angular/core';
import { MarketplaceInvoicingService } from '@core/api/marketplace-invoicing/marketplace-invoicing.service';
import type {
  GetUnresolvedOrderInvoicesParams,
  InvoiceStatus,
  UnresolvedOrderInvoiceDto,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { problemMessage } from '@core/interceptors/error/http-utils';
import { NavigationStore } from '@core/state';
import { InfiniteScroll, TableState, TableStateDirective } from '@core/ui';
import { closureText, isNeverArrived, unissuableReason } from '@shared/invoicing/invoice-labels';
import { SettlementPipe } from '@shared/money';
import { EmptyState, InfiniteScrollFooter, LoadError } from '@shared/ui';
import { labelledOptions } from '@shared/utils/labelled-options';
import { Card } from 'primeng/card';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { OrderInvoiceFilterPanel } from '../order-invoice-filters/order-invoice-filter-panel';
import { orderInvoiceQuery, periodWindow } from '../order-invoice-filters/order-invoice-query';

/** The two ways an order is left without an invoice — the statuses the list is narrowed by. */
type UnresolvedStatus = Extract<InvoiceStatus, 'Failed' | 'Unissuable'>;

/** An order with why it has no invoice, worked out once per fetch. */
interface UnresolvedRow {
  readonly item: UnresolvedOrderInvoiceDto;
  readonly status: string;
  readonly reason: string;
}

/**
 * "Kesilemeyenler" — the online orders left without an invoice, refused by PayFlex or not invoiceable here,
 * each with why, the last attempt first. A tap opens the order, where it is retried, held or marked as
 * invoiced elsewhere.
 *
 * <p>From our own records, not ikas: ikas does not know our invoice failed, so its list could never be
 * filtered down to these.</p>
 *
 * <p>The orders tab's shape (see {@link OrderInvoiceFilterPanel}): narrowed by status, period and order
 * number; a table on a desk, cards that scroll on a phone. A list that cannot be read says so, with its retry
 * — never "nothing went wrong".</p>
 */
@Component({
  selector: 'app-unresolved-invoices',
  imports: [
    Card,
    DatePipe,
    EmptyState,
    InfiniteScroll,
    InfiniteScrollFooter,
    LoadError,
    OrderInvoiceFilterPanel,
    SettlementPipe,
    TableModule,
    TableStateDirective,
    Tag,
  ],
  providers: [TableState],
  templateUrl: './unresolved-invoices.html',
})
export class UnresolvedInvoices {
  private readonly api = inject(MarketplaceInvoicingService);
  protected readonly list = inject(TableState<UnresolvedOrderInvoiceDto>);
  protected readonly nav = inject(NavigationStore);
  protected readonly t = injectT();

  /** The order to open, by ikas's id. */
  readonly opened = output<string>();

  protected readonly query = orderInvoiceQuery<UnresolvedStatus>();
  /** The form, by the name the panel's fields are driven by. */
  protected readonly filterForm = this.query.form;

  protected readonly statusOptions = computed(() =>
    labelledOptions(this.t, ['Failed', 'Unissuable'] as const, 'invoicing.status'),
  );

  constructor() {
    // The phone's cards scroll, the desk's table pages — the orders tab's arrangement.
    this.list
      .withInfiniteScroll(() => this.nav.isMobile())
      .withPageSize(25)
      .connectSource({
        criteria: this.query.filters,
        clear: this.query.clear,
        params: (f, page): GetUnresolvedOrderInvoicesParams => ({
          ...page,
          ...periodWindow(this.query.period()),
          Status: f.kind,
          Search: f.search?.trim() || undefined,
        }),
        // Suppressed: the list draws its own failure — a load error with a retry.
        fetch: (params) => this.api.getUnresolvedOrderInvoices(params, suppressErrors()),
      });
  }

  protected readonly rows = computed<UnresolvedRow[]>(() =>
    this.list.visibleItems().map((item) => ({
      item,
      status: this.t(`invoicing.status.${item.status}`),
      reason: this.reason(item),
    })),
  );

  /**
   * A page that failed: the phone's first, or any page of the desk's table, which is the whole view. A page
   * the phone scrolled to keeps the rows above it, its retry below them.
   */
  protected readonly failure = computed(() =>
    this.list.status() === 'error' && !this.list.loadMoreError()
      ? problemMessage(this.list.error(), this.t('invoicing.unresolved.loadFailed'))
      : null,
  );

  /** Asked again from the top — an invoice moved in the drawer, and the list moved with it. */
  reload(): void {
    this.list.reload();
  }

  /**
   * Why, in a few words: PayFlex's own for a refusal; ours for an attempt PayFlex never received, and for
   * an order that cannot be invoiced here.
   *
   * <p>An order ikas has since closed in part is stuck for that, whatever PayFlex once said: the rest is
   * invoiced elsewhere, and no retry could work. The list never holds one closed in full — it needs no
   * invoice — so a closure here is always a part.</p>
   */
  private reason(item: UnresolvedOrderInvoiceDto): string {
    if (item.closure) {
      return this.t('invoicing.unresolved.reason.closedInPart', {
        closure: closureText(item.closure, this.t),
      });
    }
    if (item.status === 'Failed') {
      if (isNeverArrived(item.errorCode)) return this.t('invoicing.unresolved.reason.neverArrived');
      return item.errorMessage
        ? this.t('invoicing.unresolved.refusedBecause', { reason: item.errorMessage })
        : this.t('invoicing.refused');
    }
    return this.t(`invoicing.unresolved.reason.${unissuableReason(item.errorCode)}`);
  }
}
