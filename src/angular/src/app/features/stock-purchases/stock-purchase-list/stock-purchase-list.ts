import { DatePipe } from '@angular/common';
import { Component, computed, ElementRef, inject, signal } from '@angular/core';
import { form } from '@angular/forms/signals';
import { Router, RouterLink } from '@angular/router';
import type {
  CounterpartyOptionDto,
  GetStockPurchasesParams,
  StockPurchaseListItemDto,
  StockPurchaseStatus,
} from '@core/api/models';
import { StockPurchasesService } from '@core/api/stock-purchases/stock-purchases.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { NavigationStore } from '@core/state';
import { InfiniteScroll, TableState, TableStateDirective, ViewportFit } from '@core/ui';
import { SIGNAL_FORM } from '@shared/forms';
import { FinePipe, GramPipe, SettlementPipe } from '@shared/money';
import {
  EmptyState,
  FilterPanel,
  idBackedSelection,
  InfiniteScrollFooter,
  LoadError,
  PageHeader,
  UserName,
} from '@shared/ui';
import { formatDay } from '@shared/utils/date-range';
import { labelledOptions } from '@shared/utils/labelled-options';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { DatePicker } from 'primeng/datepicker';
import { Select } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { CounterpartyStanding } from '../counterparty-standing/counterparty-standing';
import { StockPurchaseDialog } from '../stock-purchase-dialog/stock-purchase-dialog';
import { SupplierSelect } from '../supplier-select/supplier-select';

interface PurchaseFilters {
  /** The supplier's card — an id, so the criteria stay flat; the picker's own entity rides beside it. */
  counterpartyId: number | null;
  /** `null` — what the select's clear button writes — is every purchase, cancelled ones included. */
  status: StockPurchaseStatus | null;
  from: Date | null;
  to: Date | null;
}

// A factory, not a constant: `clear` hands its result straight to the model, and a shared object
// would let one screen's cleared filters alias the next one's.
const noFilters = (): PurchaseFilters => ({
  counterpartyId: null,
  status: null,
  from: null,
  to: null,
});

/**
 * Goods bought by weight (mal alışları), newest first.
 *
 * <p>Each row answers the two questions the screen is opened with — whom the tenant bought from, and
 * what it owes them for it — and then where the goods went. What a purchase owes is one figure per
 * register and never a sum: 1.200 g of 14 ayar at three dollars a gram leaves a has debt and a
 * dollar debt, and adding them would need a rate nobody agreed.</p>
 *
 * <p><b>Cancelled purchases stay on the list, marked.</b> A purchase is never edited — a wrong one
 * is cancelled and the right one recorded beside it — so the cancelled row is half of the story of
 * the one under it, and a list that hid it by default would show a correction without its cause.</p>
 *
 * <p>375 px first: rows in one box on a phone, loaded as it scrolls; the same purchases in columns,
 * paged, on a desk.</p>
 */
@Component({
  selector: 'app-stock-purchase-list',
  imports: [
    ButtonDirective,
    Card,
    CounterpartyStanding,
    DatePicker,
    DatePipe,
    EmptyState,
    FilterPanel,
    FinePipe,
    GramPipe,
    InfiniteScroll,
    InfiniteScrollFooter,
    LoadError,
    PageHeader,
    RouterLink,
    Select,
    SettlementPipe,
    SIGNAL_FORM,
    StockPurchaseDialog,
    SupplierSelect,
    TableModule,
    TableStateDirective,
    Tag,
    UserName,
    ViewportFit,
  ],
  providers: [TableState],
  templateUrl: './stock-purchase-list.html',
  host: { class: 'block' },
})
export class StockPurchaseList {
  /** The end of what the page draws: the table is fitted to the screen up to here ({@link ViewportFit}). */
  protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

  private readonly api = inject(StockPurchasesService);
  private readonly router = inject(Router);
  protected readonly nav = inject(NavigationStore);
  protected readonly table = inject(TableState<StockPurchaseListItemDto>);
  protected readonly t = injectT();

  private readonly filters = signal<PurchaseFilters>(noFilters());

  /** A filter form has no validators — the model *is* the criteria. */
  protected readonly filterForm = form(this.filters);

  /**
   * The supplier the list is narrowed to, as the picker shows it. The criteria hold only the id; this
   * keeps the card beside it and drops it the moment the id is cleared from anywhere else — the
   * panel's "clear filters", for one.
   */
  protected readonly supplier = idBackedSelection<CounterpartyOptionDto>(
    this.filterForm.counterpartyId().value,
  );

  protected readonly statusOptions = computed(() =>
    labelledOptions(this.t, ['Completed', 'Cancelled'] as const, 'stockPurchase.status'),
  );

  constructor() {
    this.table
      .withInfiniteScroll(() => this.nav.isMobile())
      .connectSource({
        criteria: this.filters,
        clear: () => this.filters.set(noFilters()),
        params: (f, page): GetStockPurchasesParams => ({
          ...page,
          CounterpartyId: f.counterpartyId,
          Status: f.status,
          // The calendar day that was picked, never an instant: the endpoint takes `DateOnly`, and
          // local midnight as an instant is the day before in UTC.
          From: formatDay(f.from),
          To: formatDay(f.to),
        }),
        // Suppressed because the template renders the failure inline — otherwise one failed page
        // reaches the user twice.
        fetch: (params) => this.api.getStockPurchases(params, suppressErrors()),
      });
  }

  protected readonly rows = this.table.visibleItems;

  /**
   * A page that failed and took the view with it: the phone's first page, or any page of the desk's
   * table. A page the phone scrolled to keeps the rows above it, and its retry is in the footer.
   */
  protected readonly loadFailed = this.table.viewFailed;

  /** Loaded and holding nothing — as opposed to still loading, or failed. */
  protected readonly isEmpty = computed(() => this.table.hasValue() && this.table.isEmpty());

  // ── A new purchase ───────────────────────────────────────────────────────

  protected readonly dialogOpen = signal(false);

  /**
   * Takes the user to the purchase they just recorded.
   *
   * <p>Its own try/catch: this runs out of the dialog's submit action, and a rejection escaping
   * there is swallowed by `FormRoot`. If the page cannot be reached — a chunk that failed to load —
   * the user is still on this list, so the list is read again and shows the new purchase on top.</p>
   */
  protected async openRecorded(id: number): Promise<void> {
    try {
      if (await this.router.navigate(['/stock-purchases', id])) return;
    } catch {
      // Falls through to the reload: the purchase exists either way.
    }

    this.table.reload();
  }

  /** The desk table's row is the link; a phone row is an anchor of its own. */
  protected openPurchase(id: number): void {
    void this.router.navigate(['/stock-purchases', id]);
  }
}
