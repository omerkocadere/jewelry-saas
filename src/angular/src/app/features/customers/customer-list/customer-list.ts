import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import { Router } from '@angular/router';
import { CustomerTagsService } from '@core/api/customer-tags/customer-tags.service';
import { CustomersService } from '@core/api/customers/customers.service';
import type {
  CustomerBalanceFilter,
  CustomerListItemDto,
  CounterpartyRole,
  CustomerType,
  GetCustomersParams,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { NavigationStore, SessionStore } from '@core/state';
import { ConfirmDialogHelper, InfiniteScroll, TableState, TableStateDirective } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import { balanceToneClass, SettlementPipe } from '@shared/money';
import { PhonePipe } from '@shared/phone';
import {
  EmptyState,
  FilterPanel,
  GuideDrawer,
  InfiniteScrollFooter,
  LoadError,
  PageHeader,
} from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { CustomerFormDialog } from '../customer-form-dialog/customer-form-dialog';
import { tagSeverity } from '../tag-severity';

interface CustomerFilters {
  type: CustomerType | null;
  role: CounterpartyRole | null;
  city: string;
  tagIds: number[] | null;
  balanceState: CustomerBalanceFilter | null;
  marketingConsent: boolean | null;
  searchTerm: string;
}

const noFilters = (): CustomerFilters => ({
  type: null,
  role: null,
  city: '',
  tagIds: null,
  balanceState: null,
  marketingConsent: null,
  searchTerm: '',
});

/**
 * The customer list.
 *
 * Cards on a phone, a table on a desk — not a preference toggle but the viewport, because there is
 * no version of this list that works as a nine-column table at 375px and the jeweler reading it is
 * usually holding one. The card carries exactly what the counter asks: who, their number, what they
 * owe, and when they were last seen.
 *
 * Deliberately not cached anywhere: every row shows a live current-account balance, and a stale one
 * tells a seller that a customer who settled this morning still owes money.
 */
@Component({
  selector: 'app-customer-list',
  imports: [
    GuideDrawer,
    ButtonDirective,
    Card,
    CustomerFormDialog,
    DatePipe,
    EmptyState,
    FilterPanel,
    InfiniteScroll,
    InfiniteScrollFooter,
    InputText,
    LoadError,
    PageHeader,
    PhonePipe,
    Select,
    SettlementPipe,
    SIGNAL_FORM,
    TableModule,
    TableStateDirective,
    Tag,
  ],
  providers: [TableState],
  templateUrl: './customer-list.html',
})
export class CustomerList {
  private readonly api = inject(CustomersService);
  private readonly tagsApi = inject(CustomerTagsService);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly session = inject(SessionStore);
  protected readonly nav = inject(NavigationStore);
  protected readonly table = inject(TableState<CustomerListItemDto>);
  protected readonly t = injectT();

  /** The chip colour the shop chose for each tag. */
  protected readonly tagSeverity = tagSeverity;

  private readonly filters = signal<CustomerFilters>(noFilters());
  /** No schema: a filter cannot be invalid, so the form is here purely for `[formField]`. */
  protected readonly filterForm = form(this.filters);

  protected readonly balanceTone = balanceToneClass;

  /**
   * The tag catalog. A resource of its own rather than a `LookupData` member: tags belong to this
   * feature alone, and `LookupData` is the session-wide set every screen already pays for.
   */
  private readonly tagsResource = rxResource({
    params: () => ({}),
    stream: () => this.tagsApi.getCustomerTags(),
  });

  protected readonly tags = valueOr(this.tagsResource, []);

  protected readonly typeOptions = computed(() =>
    (['Individual', 'Corporate'] as const).map((value) => ({
      value,
      label: this.t(`customer.type.${value}`),
    })),
  );

  protected readonly balanceOptions = computed(() =>
    (['Debtor', 'Creditor', 'Settled'] as const).map((value) => ({
      value,
      label: this.t(`customer.balanceState.${value}`),
    })),
  );

  /**
   * Customers, wholesalers or workshops. Offered only to those the server shows a supplier's card
   * to at all — for a seller every row is a customer, and a filter with one answer is noise.
   */
  protected readonly roleOptions = computed(() =>
    (['Customer', 'Wholesaler', 'Workshop'] as const).map((value) => ({
      value,
      label: this.t(`customer.role.${value}`),
    })),
  );

  // ── Dialog state ─────────────────────────────────────────────────
  protected readonly formVisible = signal(false);
  /** Which card the form dialog is editing — `null` opens it on a blank one. */
  protected readonly editingId = signal<number | null>(null);

  constructor() {
    // Accumulate only on the phone: the card list scrolls, the desktop table pages. `first` is
    // linked to the whole query, so switching between them starts from page 1 rather than showing
    // the accumulated tail of the view just left.
    this.table
      .withInfiniteScroll(() => this.nav.isMobile())
      .connectSource({
        criteria: this.filters,
        clear: () => this.filters.set(noFilters()),
        params: (f, page): GetCustomersParams => ({
          ...page,
          SearchTerm: f.searchTerm || undefined,
          Type: f.type,
          Role: f.role,
          City: f.city || undefined,
          TagIds: f.tagIds,
          BalanceState: f.balanceState,
          MarketingConsent: f.marketingConsent,
        }),
        // Suppressed because the template renders the failure inline — otherwise one failed page
        // reaches the user twice.
        fetch: (params) => this.api.getCustomers(params, suppressErrors()),
      });
  }

  /** What the current viewport renders: one page, or everything scrolled so far. */
  protected readonly rows = this.table.visibleItems;

  protected readonly isEmpty = this.table.isEmpty;

  protected openCustomer(id: number): void {
    void this.router.navigate(['/customers', id]);
  }

  protected openCreate(): void {
    this.editingId.set(null);
    this.formVisible.set(true);
  }

  /**
   * The id, not the row: a `CustomerListItemDto` carries half of what the form writes, so the dialog
   * fetches the full card itself.
   */
  protected editCustomer(id: number): void {
    this.editingId.set(id);
    this.formVisible.set(true);
  }

  /**
   * Delete is admin-only here, matching the card. The usual rejection — an unsettled current account
   * — comes back from the server named, and the error interceptor already reports it, so the helper
   * owns the dialog, the call and the toast and there is nothing to add.
   */
  protected deleteCustomer(row: CustomerListItemDto): void {
    this.confirm.confirmDelete(() => this.api.deleteCustomer(row.id), {
      message: this.t('customer.deleteConfirm', { name: row.fullName }),
      successMessage: this.t('customer.deleteSuccess'),
      onSuccess: () => this.table.reload(),
    });
  }

  protected onSaved(): void {
    this.table.reload();
  }
}
