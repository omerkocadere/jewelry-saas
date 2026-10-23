import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { maxLength, form } from '@angular/forms/signals';
import { Router } from '@angular/router';
import type {
  GetOrderCustomersParams,
  OrderCustomerDto,
  PaginatedListOfOrderCustomerDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { problemMessage } from '@core/interceptors/error/http-utils';
import { NavigationStore } from '@core/state';
import { InfiniteScroll, TableState, TableStateDirective } from '@core/ui';
import { SIGNAL_FORM } from '@shared/forms';
import { PhonePipe } from '@shared/phone';
import { EmptyState, FilterPanel, InfiniteScrollFooter, LoadError, PageHeader } from '@shared/ui';
import { Card } from 'primeng/card';
import { IconField } from 'primeng/iconfield';
import { InputIcon } from 'primeng/inputicon';
import { InputText } from 'primeng/inputtext';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';

/**
 * The shop's WhatsApp customers — Ünal Bey's "WhatsApp müşterileri": one row per customer (the phone and the name),
 * how many times they bought, how many orders came back, and when they last ordered. A tap opens the order list on
 * their orders. Read from the orders themselves: there is no customer table.
 */
@Component({
  selector: 'app-customer-list',
  imports: [
    Card,
    DatePipe,
    EmptyState,
    FilterPanel,
    IconField,
    InfiniteScroll,
    InfiniteScrollFooter,
    InputIcon,
    InputText,
    LoadError,
    PageHeader,
    PhonePipe,
    SIGNAL_FORM,
    TableModule,
    TableStateDirective,
    Tag,
  ],
  providers: [TableState],
  templateUrl: './customer-list.html',
})
export class CustomerList {
  private readonly api = inject(OrderTrackingService);
  private readonly router = inject(Router);
  protected readonly nav = inject(NavigationStore);
  protected readonly t = injectT();
  protected readonly customers = inject(
    TableState<OrderCustomerDto, PaginatedListOfOrderCustomerDto>,
  );

  private readonly criteria = signal({ search: '' });
  protected readonly filterForm = form(this.criteria, (path) => maxLength(path.search, 100));

  constructor() {
    this.customers
      .withInfiniteScroll(() => this.nav.isMobile())
      .withPageSize(25)
      .connectSource({
        criteria: this.criteria,
        clear: () => this.criteria.set({ search: '' }),
        params: (f, page): GetOrderCustomersParams => ({ ...page, SearchTerm: f.search }),
        // Suppressed: the page draws its own failure, with a retry.
        fetch: (params) => this.api.getOrderCustomers(params, suppressErrors()),
      });
  }

  protected readonly failure = computed(() =>
    this.customers.status() === 'error' && !this.customers.loadMoreError()
      ? problemMessage(this.customers.error(), this.t('orderTracking.customers.loadFailed'))
      : null,
  );

  /** The order list, on this customer's orders. */
  protected open(customer: OrderCustomerDto): void {
    void this.router.navigate(['/order-tracking'], { queryParams: { customer: customer.key } });
  }
}
