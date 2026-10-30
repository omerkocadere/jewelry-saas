import { DatePipe } from '@angular/common';
import { Component, computed, ElementRef, inject, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { form } from '@angular/forms/signals';
import { Router, RouterLink } from '@angular/router';
import { CurrentAccountsService } from '@core/api/current-accounts/current-accounts.service';
import type {
  CounterpartyRole,
  CounterpartyBalanceFilter,
  CounterpartyBalanceRowDto,
  CurrentAccountBalanceTotalDto,
  DisplayCurrency,
  GetBalancesParams,
  GetBalanceTotalsParams,
  SettlementUnit,
} from '@core/api/models';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { NavigationStore, SessionStore } from '@core/state';
import { InfiniteScroll, TableState, TableStateDirective, ViewportFit } from '@core/ui';
import { heldValue } from '@core/utils/resource-value';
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
import { balanceStateOptions, cardRoleOptions } from '../card-kind';

interface BalanceFilters {
  /** `null` — what the select's clear button writes — is every account. */
  balanceState: CounterpartyBalanceFilter | null;
  /** Customers, wholesalers or workshops; `null` is every card the reader may see. */
  role: CounterpartyRole | null;
  searchTerm: string;
}

const defaults = (): BalanceFilters => ({
  balanceState: null,
  role: null,
  searchTerm: '',
});

/** One register's figure on one side of the totals strip — positive, or nought where that side holds none. */
interface TotalCell {
  readonly unit: SettlementUnit;
  readonly amount: number;
}

/** One line of the totals strip: whose side it is, and a figure for every register the list holds. */
interface TotalSide {
  readonly label: string;
  /** `1` for what the cards owe the tenant, `-1` for what it owes them — the sign {@link balanceToneClass} reads. */
  readonly direction: 1 | -1;
  readonly cells: readonly TotalCell[];
  /** Nothing on this side in any register — the line says so once instead of drawing a row of dashes. */
  readonly isSettled: boolean;
}

/**
 * Who owes the tenant, oldest debt first — the call list.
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
    RouterLink,
    SIGNAL_FORM,
    Select,
    SettlementPipe,
    TableModule,
    TableStateDirective,
    Tag,
    ViewportFit,
  ],
  providers: [TableState],
  templateUrl: './balance-list.html',
  host: { class: 'block' },
})
export class BalanceList {
  /** The end of what the page draws: the table is fitted to the screen up to here ({@link ViewportFit}). */
  protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

  private readonly api = inject(CurrentAccountsService);
  private readonly router = inject(Router);
  private readonly lookup = inject(LookupData);
  protected readonly session = inject(SessionStore);
  protected readonly nav = inject(NavigationStore);
  protected readonly table = inject(TableState<CounterpartyBalanceRowDto>);
  protected readonly t = injectT();

  private readonly filters = signal<BalanceFilters>(defaults());
  protected readonly filterForm = form(this.filters);

  /**
   * Which register the ageing columns describe — a view mode, not a filter: it changes what the
   * numbers mean, never which rows come back. Held outside {@link filters} so the panel's badge and
   * its Clear button count only what actually narrows the list, and so clearing the filters does not
   * throw away the register the user is reading. `params` reads it, which is all it takes to refetch.
   *
   * Seeded from the tenant's preferred currency, not a hard `'TRY'`: a USD-preferring tenant's call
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
  protected readonly stateOptions = computed(() => balanceStateOptions(this.t));

  /**
   * Customers, wholesalers or workshops — "atölyelere borcum" is this list narrowed to workshops.
   * Offered only to those the server shows a supplier's card to at all: for a seller every row is a
   * customer, and a filter with one answer is noise.
   */
  protected readonly roleOptions = computed(() => cardRoleOptions(this.t));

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
          Role: f.role,
          SearchTerm: f.searchTerm,
        }),
        // Suppressed because the template renders the failure inline — otherwise one failed page
        // reaches the user twice.
        fetch: (params) => this.api.getBalances(params, suppressErrors()),
      });
  }

  protected readonly rows = this.table.visibleItems;

  protected readonly isEmpty = this.table.isEmpty;

  // ── What the list adds up to ─────────────────────────────────────────

  /**
   * The totals, asked with the filters the list was last asked with — debounced, a too-short search
   * held back — so the line above the table never runs ahead of the rows under it. Every page of
   * them: the server sums the whole filtered book, not the rows scrolled into view.
   *
   * The ageing register is not in it: that picks which columns are aged and removes no row.
   *
   * Asked again with the list whenever the list is asked again — the panel's refresh, the load
   * error's retry — through the table's `reloads`, so no path that refreshes the rows leaves the line
   * above them telling an older story.
   */
  private readonly totalsResource = rxResource({
    params: (): { query: GetBalanceTotalsParams; reload: number } => {
      const applied = this.table.appliedCriteria() as Partial<BalanceFilters>;

      return {
        query: {
          BalanceState: applied.balanceState ?? undefined,
          Role: applied.role ?? undefined,
          SearchTerm: applied.searchTerm,
        },
        reload: this.table.reloads(),
      };
    },
    stream: ({ params }) => this.api.getBalanceTotals(params.query),
  });

  /** Held through the next read, so the line does not blank each time a filter moves. */
  private readonly totals = heldValue(this.totalsResource);

  /**
   * The two lines of the totals strip — what the listed cards owe the tenant, and what the tenant owes
   * them (a workshop's has and its labour among it) — over **one column per register the list holds**,
   * so a register's figure on one line has the other line's figure for the same register under it.
   * Never netted: two lines, and a column per unit because grams and lira share no scale.
   */
  protected readonly totalSides = computed<TotalSide[]>(() => {
    const totals = this.totals() ?? [];

    const sideOf = (
      label: string,
      direction: TotalSide['direction'],
      amountOf: (total: CurrentAccountBalanceTotalDto) => number,
    ): TotalSide => {
      const cells = totals.map((total) => ({ unit: total.unit, amount: amountOf(total) }));

      return { label, direction, cells, isSettled: cells.every((cell) => cell.amount <= 0) };
    };

    return [
      sideOf(this.t('counterparty.totals.receivable'), 1, (total) => total.receivable),
      sideOf(this.t('counterparty.totals.payable'), -1, (total) => total.payable),
    ];
  });

  protected readonly hasTotals = computed(() => this.totalSides().some((side) => !side.isSettled));

  protected whatsappFor(phone: string | null | undefined): string | null {
    return phone ? whatsappUrl(phone) : null;
  }

  protected openCounterparty(id: number): void {
    void this.router.navigate(['/counterparties', id]);
  }
}
