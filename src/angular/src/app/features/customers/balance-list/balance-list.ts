import { DatePipe } from '@angular/common';
import { Component, computed, inject, linkedSignal, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { form } from '@angular/forms/signals';
import { Router } from '@angular/router';
import { CurrentAccountsService } from '@core/api/current-accounts/current-accounts.service';
import type {
  CustomerBalanceFilter,
  CustomerBalanceRowDto,
  DisplayCurrency,
  GetBalancesParams,
  SettlementUnit,
} from '@core/api/models';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { NavigationStore } from '@core/state';
import { InfiniteScroll, TableState, TableStateDirective } from '@core/ui';
import { SIGNAL_FORM } from '@shared/forms';
import { balanceToneClass, SettlementPipe, settlementUnitOptions } from '@shared/money';
import { PhonePipe } from '@shared/phone';
import {
  EmptyState,
  FilterPanel,
  GuideDrawer,
  InfiniteScrollFooter,
  LoadError,
  PageHeader,
  whatsappUrl,
} from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';

interface BalanceFilters {
  /** `null` — what the select's clear button writes — is every account. */
  balanceState: CustomerBalanceFilter | null;
  searchTerm: string;
}

const defaults = (): BalanceFilters => ({
  balanceState: null,
  searchTerm: '',
});

/**
 * Who owes the shop, oldest debt first — the call list.
 *
 * Ageing answers what a balance cannot: two customers owing 50,000 are not the same customer if one
 * bought yesterday and the other stopped paying in March. It is shown for one register at a time
 * because grams and lira share no scale; the balance chips still show every open one.
 *
 * The phone card puts the phone number one tap from the number owed, which is the whole errand.
 */
@Component({
  selector: 'app-balance-list',
  imports: [
    ButtonDirective,
    Card,
    DatePipe,
    EmptyState,
    FilterPanel,
    FormsModule,
    GuideDrawer,
    InfiniteScroll,
    InfiniteScrollFooter,
    InputText,
    LoadError,
    PageHeader,
    PhonePipe,
    SIGNAL_FORM,
    Select,
    SettlementPipe,
    TableModule,
    TableStateDirective,
    Tag,
  ],
  providers: [TableState],
  templateUrl: './balance-list.html',
})
export class BalanceList {
  private readonly api = inject(CurrentAccountsService);
  private readonly router = inject(Router);
  private readonly lookup = inject(LookupData);
  protected readonly nav = inject(NavigationStore);
  protected readonly table = inject(TableState<CustomerBalanceRowDto>);
  protected readonly t = injectT();

  private readonly filters = signal<BalanceFilters>(defaults());
  protected readonly filterForm = form(this.filters);

  /**
   * Which register the ageing columns describe — a view mode, not a filter: it changes what the
   * numbers mean, never which rows come back. Held outside {@link filters} so the panel's badge and
   * its Clear button count only what actually narrows the list, and so clearing the filters does not
   * throw away the register the user is reading. `params` reads it, which is all it takes to refetch.
   *
   * Seeded from the tenant's preferred currency, not a hard `'TRY'`: a USD-preferring shop's call
   * list used to open sorted by an all-zero lira register. A linked signal, because the lookup may
   * resolve after this screen is already up — but the reseed only lands while the value still
   * equals the previous seed. Once the jeweler has picked a register themselves, a late lookup (or
   * an admin saving a currency change) must not flip the columns under them.
   */
  protected readonly agedUnit = linkedSignal<DisplayCurrency, SettlementUnit>({
    source: this.lookup.preferredCurrency,
    computation: (preferred, prev) =>
      prev !== undefined && prev.value !== prev.source ? prev.value : preferred,
  });

  protected readonly balanceTone = balanceToneClass;

  protected readonly unitOptions = computed(() => settlementUnitOptions(this.t));

  /** Three narrowings; clearing the select (its placeholder) is the fourth choice — all of them. */
  protected readonly stateOptions = computed(() =>
    (['Debtor', 'Creditor', 'Settled'] as CustomerBalanceFilter[]).map((value) => ({
      value,
      label: this.t(`customer.balanceState.${value}`),
    })),
  );

  constructor() {
    this.table
      .withInfiniteScroll(() => this.nav.isMobile())
      .connectSource({
        criteria: this.filters,
        clear: () => this.filters.set(defaults()),
        params: (f, page): GetBalancesParams => ({
          ...page,
          AgedUnit: this.agedUnit(),
          BalanceState: f.balanceState,
          SearchTerm: f.searchTerm || undefined,
        }),
        // Suppressed because the template renders the failure inline — otherwise one failed page
        // reaches the user twice.
        fetch: (params) => this.api.getBalances(params, suppressErrors()),
      });
  }

  protected readonly rows = this.table.visibleItems;

  protected readonly isEmpty = this.table.isEmpty;

  protected whatsappFor(phone: string | null | undefined): string | null {
    return phone ? whatsappUrl(phone) : null;
  }

  protected openCustomer(id: number): void {
    void this.router.navigate(['/customers', id]);
  }
}
