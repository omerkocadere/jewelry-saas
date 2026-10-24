import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { lastValueFrom } from 'rxjs';
import { maxLength, form } from '@angular/forms/signals';
import { Router } from '@angular/router';
import type {
  GetOrderCustomersParams,
  OrderCustomerDto,
  PaginatedListOfOrderCustomerDto,
  WhatsAppCustomerDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { problemMessage } from '@core/interceptors/error/http-utils';
import { NavigationStore } from '@core/state';
import { ConfirmDialogHelper, InfiniteScroll, TableState, TableStateDirective } from '@core/ui';
import { SIGNAL_FORM } from '@shared/forms';
import { PhonePipe } from '@shared/phone';
import { EmptyState, FilterPanel, InfiniteScrollFooter, LoadError, PageHeader } from '@shared/ui';
import type { MenuItem } from 'primeng/api';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { IconField } from 'primeng/iconfield';
import { InputIcon } from 'primeng/inputicon';
import { InputText } from 'primeng/inputtext';
import { Menu } from 'primeng/menu';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { CustomerDialog } from './customer-dialog';

/**
 * The shop's WhatsApp customers — Ünal Bey's "WhatsApp müşterileri": one row per customer record (the phone and the
 * name), how many times they bought, how many orders came back, and when they last ordered. A tap opens the order list
 * on their orders; each row's menu edits the customer, starts an order for them, or deletes a record opened by mistake.
 */
@Component({
  selector: 'app-customer-list',
  imports: [
    ButtonDirective,
    Card,
    CustomerDialog,
    DatePipe,
    EmptyState,
    FilterPanel,
    IconField,
    InfiniteScroll,
    InfiniteScrollFooter,
    InputIcon,
    InputText,
    LoadError,
    Menu,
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
  private readonly confirm = inject(ConfirmDialogHelper);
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
    this.customers.viewFailed()
      ? problemMessage(this.customers.error(), this.t('orderTracking.customers.loadFailed'))
      : null,
  );

  /** The order list, on this customer's orders. */
  protected open(customer: OrderCustomerDto): void {
    void this.router.navigate(['/order-tracking'], { queryParams: { customer: customer.key } });
  }

  // ── add, edit, delete ────────────────────────────────────────────────────

  protected readonly dialogOpen = signal(false);
  /** The customer the dialog edits; null adds one. */
  protected readonly editing = signal<WhatsAppCustomerDto | null>(null);
  /** The row menu's items — one popup for every row, filled with the row tapped. */
  protected readonly menuItems = signal<MenuItem[]>([]);

  protected add(): void {
    this.editing.set(null);
    this.dialogOpen.set(true);
  }

  protected edit(customer: OrderCustomerDto): void {
    this.editing.set({
      id: customer.id,
      customerName: customer.name,
      phone: customer.phone,
      city: customer.city,
      district: customer.district,
      addressLine: customer.addressLine,
    });
    this.dialogOpen.set(true);
  }

  /** A new customer typed as one already recorded: that one, in the dialog, instead of a second. */
  protected async openExisting(id: number): Promise<void> {
    const customer = await lastValueFrom(this.api.getWhatsAppCustomer(id)).catch(() => null);
    if (!customer) return;
    this.editing.set(customer);
    this.dialogOpen.set(true);
  }

  protected openMenu(event: Event, customer: OrderCustomerDto, menu: Menu): void {
    event.stopPropagation();
    this.menuItems.set([
      {
        label: this.t('orderTracking.customers.edit'),
        icon: 'pi pi-pencil',
        command: () => this.edit(customer),
      },
      {
        label: this.t('orderTracking.customers.newOrder'),
        icon: 'pi pi-plus',
        command: () =>
          void this.router.navigate(['/order-tracking/new'], {
            queryParams: { customer: customer.id },
          }),
      },
      { separator: true },
      // A record with an order is not deleted: a mistaken duplicate goes by merging it into the right customer.
      customer.allOrders > 0
        ? {
            label: this.t('orderTracking.customers.deleteBlocked', { count: customer.allOrders }),
            icon: 'pi pi-trash',
            disabled: true,
          }
        : {
            label: this.t('orderTracking.customers.delete'),
            icon: 'pi pi-trash',
            command: () => this.remove(customer),
          },
    ]);
    // Shown, not toggled: a tap on another row's button while one menu is open opens this row's.
    menu.show(event);
  }

  private remove(customer: OrderCustomerDto): void {
    this.confirm.confirmAction(() => this.api.deleteWhatsAppCustomer(customer.id), {
      header: this.t('orderTracking.customers.delete'),
      message: this.t('orderTracking.customers.deleteMessage', { name: customer.name }),
      successMessage: this.t('orderTracking.customers.deleted'),
      severity: 'error',
      acceptLabel: this.t('orderTracking.customers.delete'),
      acceptIcon: 'pi pi-trash',
      acceptSeverity: 'danger',
      onSuccess: () => this.customers.refresh(),
    });
  }
}
