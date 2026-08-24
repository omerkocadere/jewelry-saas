import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { form } from '@angular/forms/signals';
import { Router } from '@angular/router';
import { CurrentAccountsService } from '@core/api/current-accounts/current-accounts.service';
import type {
  CustomerBalanceFilter,
  CustomerBalanceRowDto,
  GetBalancesParams,
  SettlementUnit,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { NavigationStore } from '@core/state';
import { InfiniteScroll, TableState, TableStateDirective } from '@core/ui';
import { SIGNAL_FORM } from '@shared/forms';
import { PhonePipe } from '@shared/pipes/phone.pipe';
import { EmptyState, FilterPanel, InfiniteScrollFooter, PageHeader, whatsappUrl } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { balanceToneClass, SETTLEMENT_UNITS, SettlementPipe } from '@shared/valuables/settlement';

interface BalanceFilters {
  agedUnit: SettlementUnit;
  balanceState: CustomerBalanceFilter;
  searchTerm: string;
}

const defaults = (): BalanceFilters => ({
  agedUnit: 'TRY',
  balanceState: 'Debtor',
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
    DatePipe,
    TableModule,
    ButtonDirective,
    Card,
    Message,
    Select,
    InputText,
    Tag,
    EmptyState,
    PageHeader,
    FilterPanel,
    TableStateDirective,
    InfiniteScroll,
    InfiniteScrollFooter,
    SettlementPipe,
    PhonePipe,
    SIGNAL_FORM,
  ],
  providers: [TableState],
  templateUrl: './balance-list.html',
})
export class BalanceList {
  private readonly api = inject(CurrentAccountsService);
  private readonly router = inject(Router);
  protected readonly nav = inject(NavigationStore);
  protected readonly table = inject(TableState<CustomerBalanceRowDto>);
  protected readonly t = injectT();

  private readonly filters = signal<BalanceFilters>(defaults());
  protected readonly filterForm = form(this.filters);

  protected readonly balanceTone = balanceToneClass;

  protected readonly unitOptions = computed(() =>
    SETTLEMENT_UNITS.map((value) => ({ value, label: this.t(`settlementUnit.${value}`) })),
  );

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
          AgedUnit: f.agedUnit,
          BalanceState: f.balanceState,
          SearchTerm: f.searchTerm || undefined,
        }),
        fetch: (params) => this.api.getBalances(params),
      });
  }

  protected readonly rows = computed(() =>
    this.nav.isMobile() ? this.table.accumulatedItems() : this.table.items(),
  );

  protected readonly isEmpty = computed(
    () => this.table.status() !== 'loading' && this.rows().length === 0,
  );

  /** The unit the ageing columns describe, for the column headings and the card caption. */
  protected readonly agedUnit = computed(() => this.filters().agedUnit);

  protected whatsappFor(phone: string | null | undefined): string | null {
    return phone ? whatsappUrl(phone) : null;
  }

  protected openCustomer(id: number): void {
    void this.router.navigate(['/customers', id]);
  }
}
