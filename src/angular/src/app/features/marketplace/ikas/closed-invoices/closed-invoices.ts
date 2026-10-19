import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, output } from '@angular/core';
import { MarketplaceIkasService } from '@core/api/marketplace-ikas/marketplace-ikas.service';
import { MarketplaceInvoicingService } from '@core/api/marketplace-invoicing/marketplace-invoicing.service';
import type {
  ClosedOrderInvoiceDto,
  GetClosedOrderInvoicesParams,
  OrderClosure,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { problemMessage } from '@core/interceptors/error/http-utils';
import { NavigationStore } from '@core/state';
import { InfiniteScroll, TableState, TableStateDirective } from '@core/ui';
import { closureText } from '@shared/invoicing/invoice-labels';
import { SettlementPipe } from '@shared/money';
import { EmptyState, InfiniteScrollFooter, LoadError } from '@shared/ui';
import { createBusyTracker } from '@shared/utils/busy-tracker';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { lastValueFrom } from 'rxjs';
import { OrderInvoiceFilterPanel } from '../order-invoice-filters/order-invoice-filter-panel';
import { orderInvoiceQuery, periodWindow } from '../order-invoice-filters/order-invoice-query';

/** The four kinds of closure, partial ones beside their whole — the order the kind filter offers them in. */
const CLOSURES: readonly OrderClosure[] = [
  'Cancelled',
  'PartiallyCancelled',
  'Refunded',
  'PartiallyRefunded',
];

/** A closure with its kind in words, worked out once per fetch. */
interface ClosedRow {
  readonly item: ClosedOrderInvoiceDto;
  readonly closure: string;
}

/**
 * "İptal / İade" — the online orders ikas cancelled or refunded, all or in part, after their invoice was sent.
 * The invoice still stands at GİB, so the owner may owe a credit note; each row stays until they say it is
 * dealt with ("Hallettim"), which hides the warning and touches nothing else. A tap opens the order.
 *
 * <p>The orders tab's shape (see {@link OrderInvoiceFilterPanel}): narrowed by kind, period and order number;
 * a table on a desk, cards that scroll on a phone.</p>
 */
@Component({
  selector: 'app-closed-invoices',
  imports: [
    ButtonDirective,
    Card,
    DatePipe,
    EmptyState,
    InfiniteScroll,
    InfiniteScrollFooter,
    LoadError,
    NgTemplateOutlet,
    OrderInvoiceFilterPanel,
    SettlementPipe,
    TableModule,
    TableStateDirective,
    Tag,
  ],
  providers: [TableState],
  templateUrl: './closed-invoices.html',
})
export class ClosedInvoices {
  private readonly api = inject(MarketplaceInvoicingService);
  private readonly ordersApi = inject(MarketplaceIkasService);
  protected readonly list = inject(TableState<ClosedOrderInvoiceDto>);
  protected readonly nav = inject(NavigationStore);
  protected readonly t = injectT();

  /** The order to open, by ikas's id. */
  readonly opened = output<string>();

  /** A row was answered for, by ikas's id — the tab's count is the page's to ask again. */
  readonly handled = output<string>();

  protected readonly query = orderInvoiceQuery<OrderClosure>();
  /** The form, by the name the panel's fields are driven by. */
  protected readonly filterForm = this.query.form;

  protected readonly closureOptions = computed(() =>
    CLOSURES.map((value) => ({ value, label: closureText(value, this.t) })),
  );

  /** Which row's "Hallettim" is on its way, so its button spins and no second tap sends it twice. */
  protected readonly handling = createBusyTracker<string>();

  constructor() {
    // The phone's cards scroll, the desk's table pages — the orders tab's arrangement.
    this.list
      .withInfiniteScroll(() => this.nav.isMobile())
      .withPageSize(25)
      .connectSource({
        criteria: this.query.filters,
        clear: this.query.clear,
        params: (f, page): GetClosedOrderInvoicesParams => ({
          ...page,
          ...periodWindow(this.query.period()),
          Closure: f.kind,
          Search: f.search?.trim() || undefined,
        }),
        // Suppressed: the list draws its own failure — a load error with a retry.
        fetch: (params) => this.api.getClosedOrderInvoices(params, suppressErrors()),
      });
  }

  protected readonly rows = computed<ClosedRow[]>(() =>
    this.list.visibleItems().map((item) => ({ item, closure: closureText(item.closure, this.t) })),
  );

  /**
   * A page that failed: the phone's first, or any page of the desk's table, which is the whole view. A page
   * the phone scrolled to keeps the rows above it, its retry below them.
   */
  protected readonly failure = computed(() =>
    this.list.status() === 'error' && !this.list.loadMoreError()
      ? problemMessage(this.list.error(), this.t('invoicing.closed.loadFailed'))
      : null,
  );

  /** Asked again from the top — the drawer answered for an order, or moved its invoice. */
  reload(): void {
    this.list.reload();
  }

  /**
   * "Hallettim", not asked first: it hides a warning and nothing else, as in the drawer. The list is asked
   * again whatever the answer — a refusal (answered from another tab, the invoice refused since) is the
   * global interceptor's to say, and the row then reads as it now is.
   */
  protected async handle(item: ClosedOrderInvoiceDto): Promise<void> {
    await this.handling.run(item.orderId, async () => {
      try {
        await lastValueFrom(this.ordersApi.handleIkasOrderClosure(item.orderId));
      } catch {
        // Reported by the global interceptor.
      } finally {
        this.list.reload();
        this.handled.emit(item.orderId);
      }
    });
  }
}
