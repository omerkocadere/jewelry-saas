import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, computed, inject, input, linkedSignal, model, output } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import type {
  GetTrackedOrdersParams,
  PaginatedListOfTrackedOrderListItemDto,
  TrackedOrderListItemDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { problemMessage } from '@core/interceptors/error/http-utils';
import { NavigationStore } from '@core/state';
import {
  CLOSE_BUTTON_PROPS,
  ConfirmDialogHelper,
  DrawerEscape,
  DrawerScrollBlocker,
  InfiniteScroll,
  injectModalHistory,
  TableState,
  TableStateDirective,
  ToastHelper,
} from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { PhonePipe } from '@shared/phone';
import { EmptyState, InfiniteScrollFooter, LoadError } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { DrawerModule } from 'primeng/drawer';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { CustomerForm } from '../customer-list/customer-form';
import { DuplicateIcon, fromDuplicateIcon } from '../duplicate-icon';
import { statusSeverity } from '../order-labels';

/**
 * A WhatsApp customer, opened from wherever they are named — the customers page, the order list, the order drawer, the
 * order form: who they are, the shop's note, how they buy, and their orders. Their details are edited here in place,
 * beside what they are about. An order tapped opens its own drawer over this one; closing it comes back here.
 */
@Component({
  selector: 'app-customer-drawer',
  imports: [
    ButtonDirective,
    CurrencyPipe,
    CustomerForm,
    DatePipe,
    DrawerModule,
    DrawerEscape,
    DrawerScrollBlocker,
    DuplicateIcon,
    EmptyState,
    InfiniteScroll,
    InfiniteScrollFooter,
    LoadError,
    PhonePipe,
    TableModule,
    TableStateDirective,
    Tag,
  ],
  providers: [TableState],
  templateUrl: './customer-drawer.html',
})
export class CustomerDrawer {
  private readonly api = inject(OrderTrackingService);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmDialogHelper);
  private readonly toast = inject(ToastHelper);
  protected readonly nav = inject(NavigationStore);
  protected readonly t = injectT();
  protected readonly statusSeverity = statusSeverity;
  protected readonly closeButtonProps = CLOSE_BUTTON_PROPS;
  protected readonly orders = inject(
    TableState<TrackedOrderListItemDto, PaginatedListOfTrackedOrderListItemDto>,
  );

  /** The customer on screen; null closes the drawer. */
  readonly customerId = model<number | null>(null);
  /** "Yeni sipariş" opens in a new tab: the entry form hosts it, and keeps what is typed. */
  readonly inNewTab = input(false);
  /** An order of theirs was tapped: the host opens its drawer over this one. */
  readonly orderOpened = output<number>();
  /** "Siparişlerini listede gör": the host shows the order list narrowed to this customer (key). */
  readonly listRequested = output<string>();
  /** The customer was saved, merged or deleted — the host's lists say otherwise now. */
  readonly changed = output<void>();

  protected readonly isOpen = computed(() => this.customerId() !== null);
  /** Düzenle: the details turn into the form, in place — closed again for the next customer, however this one went. */
  protected readonly editing = linkedSignal({ source: this.customerId, computation: () => false });

  constructor() {
    // Back closes the customer instead of leaving the page — the rule every modal here follows.
    injectModalHistory(this.isOpen, () => {
      this.customerId.set(null);
      return true;
    });

    this.orders
      .withInfiniteScroll(() => this.nav.isMobile())
      .withPageSize(10)
      .connectSource({
        // Both channels: the order list's "one customer" filter, newest first.
        params: (_, page): GetTrackedOrdersParams | undefined => {
          const key = this.customer()?.key;
          return key ? { ...page, CustomerKey: key, OrderBy: 'orderedAt desc' } : undefined;
        },
        // Suppressed: the drawer draws its own failure, with a retry.
        fetch: (params) => this.api.getTrackedOrders(params, suppressErrors()),
      });
  }

  private readonly customerResource = rxResource({
    params: () => this.customerId() ?? undefined,
    // Suppressed: the drawer draws its own failure, with a retry.
    stream: ({ params }) => this.api.getWhatsAppCustomer(params, suppressErrors()),
  });
  protected readonly customer = valueOr(this.customerResource, null);
  protected readonly loadFailed = computed(() =>
    this.customerResource.error()
      ? problemMessage(this.customerResource.error(), this.t('orderTracking.customers.loadFailed'))
      : null,
  );

  protected retry(): void {
    this.customerResource.reload();
  }

  protected close(): void {
    this.editing.set(false);
    this.customerId.set(null);
  }

  /** Saved in place — on a merge the drawer moves to the record that was kept. */
  protected saved(id: number): void {
    this.editing.set(false);
    if (id === this.customerId()) this.customerResource.reload();
    else this.customerId.set(id);
    this.orders.refresh();
    this.changed.emit();
  }

  protected newOrder(id: number): void {
    const url = this.router.createUrlTree(['/order-tracking/new'], {
      queryParams: { customer: id },
    });
    if (this.inNewTab()) {
      window.open(this.router.serializeUrl(url), '_blank');
      return;
    }
    // Navigating first: the drawer closing then takes back no history entry the navigation would land behind.
    void this.router.navigateByUrl(url);
    this.close();
  }

  protected showInList(key: string): void {
    this.close();
    this.listRequested.emit(key);
  }

  /** A record with an order is not deleted — said at once, with the way out (merge via Düzenle). */
  protected remove(id: number, name: string, allOrders: number): void {
    if (allOrders > 0) {
      this.toast.warn(this.t('orderTracking.customers.deleteBlocked', { count: allOrders }));
      return;
    }
    this.confirm.confirmAction(() => this.api.deleteWhatsAppCustomer(id), {
      header: this.t('orderTracking.customers.delete'),
      message: this.t('orderTracking.customers.deleteMessage', { name }),
      successMessage: this.t('orderTracking.customers.deleted'),
      severity: 'error',
      acceptLabel: this.t('orderTracking.customers.delete'),
      acceptIcon: 'pi pi-trash',
      acceptSeverity: 'danger',
      onSuccess: () => {
        this.close();
        this.changed.emit();
      },
    });
  }

  /**
   * A desk row clicked opens its order — but not a click on its "Mükerrer olabilir" icon, which opens the icon's words.
   * A phone row needs no such test: its tap is a button stretched under the row, beside the icon, not around it.
   */
  protected openOrder(event: Event, orderId: number): void {
    if (fromDuplicateIcon(event)) return;
    this.orderOpened.emit(orderId);
  }

  protected pieces(order: TrackedOrderListItemDto): string {
    return order.lines.map((line) => line.productName).join(', ');
  }
}
