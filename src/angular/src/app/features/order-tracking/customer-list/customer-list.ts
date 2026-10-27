import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { Component, computed, effect, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { maxLength, form } from '@angular/forms/signals';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { lastValueFrom } from 'rxjs';
import type {
  GetOrderCustomersParams,
  OrderCustomerDto,
  PaginatedListOfOrderCustomerDto,
  TurkeyCity,
  WhatsAppCustomerDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { problemMessage } from '@core/interceptors/error/http-utils';
import { NavigationStore } from '@core/state';
import {
  ConfirmDialogHelper,
  InfiniteScroll,
  TableState,
  TableStateDirective,
  ToastHelper,
} from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import { PhonePipe } from '@shared/phone';
import {
  EmptyState,
  Explain,
  FilterPanel,
  InfiniteScrollFooter,
  LoadError,
  PageHeader,
} from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { IconField } from 'primeng/iconfield';
import { InputIcon } from 'primeng/inputicon';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { Tooltip } from 'primeng/tooltip';
import { CustomerDrawer } from '../customer-drawer/customer-drawer';
import { OrderDetail } from '../order-detail/order-detail';
import { CustomerDialog } from './customer-dialog';

/**
 * The shop's WhatsApp customers — Ünal Bey's "WhatsApp müşterileri": one row per customer record (the phone and the
 * name), how many times they bought, how many orders came back, and when they last ordered. A tap opens the order list
 * on their orders; each row's actions edit the customer, start an order for them, or delete a record opened by mistake.
 */
@Component({
  selector: 'app-customer-list',
  imports: [
    ButtonDirective,
    Card,
    CustomerDialog,
    CustomerDrawer,
    OrderDetail,
    DatePipe,
    EmptyState,
    Explain,
    FilterPanel,
    FormsModule,
    IconField,
    InfiniteScroll,
    InfiniteScrollFooter,
    InputIcon,
    InputText,
    LoadError,
    NgTemplateOutlet,
    PageHeader,
    PhonePipe,
    RouterLink,
    SIGNAL_FORM,
    Select,
    TableModule,
    TableStateDirective,
    Tag,
    ToggleSwitch,
    Tooltip,
  ],
  providers: [TableState],
  templateUrl: './customer-list.html',
})
export class CustomerList {
  private readonly api = inject(OrderTrackingService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly confirm = inject(ConfirmDialogHelper);
  private readonly toast = inject(ToastHelper);
  protected readonly nav = inject(NavigationStore);
  protected readonly t = injectT();
  protected readonly customers = inject(
    TableState<OrderCustomerDto, PaginatedListOfOrderCustomerDto>,
  );

  private static defaults() {
    return {
      search: '',
      city: null as string | null,
      district: null as string | null,
      /** "Mükerrerler": true or nothing, as on the orders page — an unset switch is no filter, and no badge. */
      duplicatesOnly: null as true | null,
    };
  }
  /** Opened from an address that asks for the flagged customers (`duplicates=1`), the switch starts on. */
  private readonly criteria = signal({
    ...CustomerList.defaults(),
    duplicatesOnly:
      this.route.snapshot.queryParamMap.get('duplicates') === '1' ? (true as const) : null,
  });
  protected readonly filterForm = form(this.criteria, (path) => maxLength(path.search, 100));

  private readonly placesResource = rxResource({ stream: () => this.api.getTurkeyPlaces() });
  private readonly places = valueOr(this.placesResource, [] as TurkeyCity[]);
  // As `{ name }`, not bare strings: the select's own filtering folds marks only for labelled options,
  // and "istanbul" typed would otherwise miss "İstanbul".
  protected readonly cityOptions = computed(() =>
    this.places().map((place) => ({ name: place.city })),
  );
  protected readonly districtOptions = computed(() => {
    const city = this.criteria().city;
    const districts = city ? this.places().find((place) => place.city === city)?.districts : [];
    return (districts ?? []).map((name) => ({ name }));
  });

  constructor() {
    this.customers
      .withInfiniteScroll(() => this.nav.isMobile())
      .withPageSize(25)
      .connectSource({
        criteria: this.criteria,
        clear: () => this.criteria.set(CustomerList.defaults()),
        // The counts and the last order read most-first: who buys most, who returns most, who ordered last.
        descendingFirst: ['orderCount', 'returnCount', 'lastOrderedAt'],
        params: (f, page): GetOrderCustomersParams => ({
          ...page,
          SearchTerm: f.search,
          City: f.city ?? undefined,
          District: f.district ?? undefined,
          DuplicatesOnly: f.duplicatesOnly || undefined,
        }),
        // Suppressed: the page draws its own failure, with a retry.
        fetch: (params) => this.api.getOrderCustomers(params, suppressErrors()),
      });

    // The address follows the switch, as the orders page's does: a second tab, or a link, opens the same.
    effect(() => {
      const duplicates = this.customers.appliedCriteria()['duplicatesOnly'] === true ? 1 : null;
      void this.router.navigate([], {
        relativeTo: this.route,
        queryParams: { duplicates },
        queryParamsHandling: 'merge',
        replaceUrl: true,
      });
    });
  }

  protected setDuplicatesOnly(on: boolean): void {
    this.criteria.update((c) => ({ ...c, duplicatesOnly: on ? true : null }));
  }

  protected readonly failure = computed(() =>
    this.customers.viewFailed()
      ? problemMessage(this.customers.error(), this.t('orderTracking.customers.loadFailed'))
      : null,
  );

  /** Another province: its districts are another list, so the district goes with it — one write, one request. */
  protected onCityChange(city: string | null): void {
    this.criteria.update((c) => ({
      ...c,
      city,
      district: city === c.city ? c.district : null,
    }));
  }

  // ── the customer's drawer, and an order of theirs over it ────────────────

  private readonly setupResource = rxResource({ stream: () => this.api.getOrderTrackingSetup() });
  private readonly setup = valueOr(this.setupResource, null);
  protected readonly stages = computed(() => this.setup()?.stages ?? []);
  protected readonly noteChoices = computed(() => this.setup()?.choices);
  /** How many days apart "Mükerrerler" looks — the shop's own number, named in its "?". */
  protected readonly duplicateWindowDays = computed(() => this.noteChoices()?.duplicateWindowDays);

  protected readonly openCustomerId = signal<number | null>(null);
  protected readonly openOrderId = signal<number | null>(null);

  protected open(customer: OrderCustomerDto): void {
    this.openCustomerId.set(customer.id);
  }

  /** The order drawer's customer: back to their drawer when it is open under it, else their drawer over it. */
  protected onCustomerOpened(customerId: number): void {
    if (this.openCustomerId() === customerId) this.openOrderId.set(null);
    else this.openCustomerId.set(customerId);
  }

  /** "Siparişlerini listede gör": the order list, on this customer's orders. */
  protected showInList(key: string): void {
    void this.router.navigate(['/order-tracking'], { queryParams: { customer: key } });
  }

  // ── add, edit, delete ────────────────────────────────────────────────────

  protected readonly dialogOpen = signal(false);
  /** The customer the dialog edits; null adds one. */
  protected readonly editing = signal<WhatsAppCustomerDto | null>(null);

  protected add(): void {
    this.editing.set(null);
    this.dialogOpen.set(true);
  }

  protected edit(customer: OrderCustomerDto): void {
    void this.openExisting(customer.id);
  }

  /** The customer read whole — the note too — into the dialog; a new one typed as recorded opens that one instead. */
  protected async openExisting(id: number): Promise<void> {
    const customer = await lastValueFrom(this.api.getWhatsAppCustomer(id)).catch(() => null);
    if (!customer) return;
    this.editing.set(customer);
    this.dialogOpen.set(true);
  }

  protected newOrder(customer: OrderCustomerDto): void {
    void this.router.navigate(['/order-tracking/new'], { queryParams: { customer: customer.id } });
  }

  /**
   * A record with an order is not deleted — said at once, with the way out: a mistaken duplicate goes by merging it
   * into the right customer from "Düzenle".
   */
  protected remove(customer: OrderCustomerDto): void {
    if (customer.allOrders > 0) {
      this.toast.warn(
        this.t('orderTracking.customers.deleteBlocked', { count: customer.allOrders }),
      );
      return;
    }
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
