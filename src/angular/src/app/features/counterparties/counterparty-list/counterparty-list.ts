import { DatePipe } from '@angular/common';
import { Component, computed, ElementRef, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import { Router, RouterLink } from '@angular/router';
import { CounterpartyTagsService } from '@core/api/counterparty-tags/counterparty-tags.service';
import { CounterpartiesService } from '@core/api/counterparties/counterparties.service';
import type {
  CounterpartyBalanceFilter,
  CounterpartyListItemDto,
  CounterpartyRole,
  CounterpartyType,
  GetCounterpartiesParams,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { NavigationStore, SessionStore } from '@core/state';
import {
  ConfirmDialogHelper,
  InfiniteScroll,
  TableState,
  TableStateDirective,
  ViewportFit,
} from '@core/ui';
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
import {
  balanceStateOptions,
  CARD_WORDING,
  cardRoleOptions,
  cardTypeOptions,
  SUPPLIER_ROLES,
  type CardKind,
} from '../card-kind';
import { CounterpartyFormDialog } from '../counterparty-form-dialog/counterparty-form-dialog';
import { tagSeverity } from '../tag-severity';

interface CounterpartyFilters {
  type: CounterpartyType | null;
  role: CounterpartyRole | null;
  city: string;
  tagIds: number[] | null;
  balanceState: CounterpartyBalanceFilter | null;
  marketingConsent: boolean | null;
  searchTerm: string;
}

const noFilters = (): CounterpartyFilters => ({
  type: null,
  role: null,
  city: '',
  tagIds: null,
  balanceState: null,
  marketingConsent: null,
  searchTerm: '',
});

/**
 * The card list, opened on the customers (`/customers`) or on the suppliers (`/suppliers`).
 *
 * One list and two doors: a wholesaler or a workshop is a card like a customer's, with the same
 * account behind it, but it is not a customer — so it is never a row of the customers' list, and is
 * added here only through the suppliers' door. Which door this is comes from the route ({@link kind}).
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
  selector: 'app-counterparty-list',
  imports: [
    GuideDrawer,
    ButtonDirective,
    Card,
    CounterpartyFormDialog,
    DatePipe,
    EmptyState,
    FilterPanel,
    InfiniteScroll,
    InfiniteScrollFooter,
    InputText,
    LoadError,
    PageHeader,
    PhonePipe,
    RouterLink,
    Select,
    SettlementPipe,
    SIGNAL_FORM,
    TableModule,
    TableStateDirective,
    Tag,
    ViewportFit,
  ],
  providers: [TableState],
  templateUrl: './counterparty-list.html',
  host: { class: 'block' },
})
export class CounterpartyList {
  /** The end of what the page draws: the table is fitted to the screen up to here ({@link ViewportFit}). */
  protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

  private readonly api = inject(CounterpartiesService);
  private readonly tagsApi = inject(CounterpartyTagsService);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly session = inject(SessionStore);
  protected readonly nav = inject(NavigationStore);
  protected readonly table = inject(TableState<CounterpartyListItemDto>);
  protected readonly t = injectT();

  /**
   * Whose cards this list holds, bound from the route's `data` by `withComponentInputBinding()`.
   * The transform is the default: the binder hands a route with no such key `undefined`, which
   * replaces an initial value rather than leaving it.
   */
  readonly kind = input<CardKind, CardKind | undefined>('customer', {
    transform: (kind) => kind ?? 'customer',
  });

  /** What this door's screen calls itself and its rows. */
  protected readonly wording = computed(() => CARD_WORDING[this.kind()]);

  /** The chip colour the tenant chose for each tag. */
  protected readonly tagSeverity = tagSeverity;

  private readonly filters = signal<CounterpartyFilters>(noFilters());
  /** No schema: a filter cannot be invalid, so the form is here purely for `[formField]`. */
  protected readonly filterForm = form(this.filters);

  protected readonly balanceTone = balanceToneClass;

  /**
   * The tag catalog. A resource of its own rather than a `LookupData` member: tags belong to this
   * feature alone, and `LookupData` is the session-wide set every screen already pays for.
   */
  private readonly tagsResource = rxResource({
    params: () => ({}),
    stream: () => this.tagsApi.getCounterpartyTags(),
  });

  protected readonly tags = valueOr(this.tagsResource, []);

  protected readonly typeOptions = computed(() => cardTypeOptions(this.t));

  protected readonly balanceOptions = computed(() => balanceStateOptions(this.t));

  /** Wholesalers or workshops — the one question the suppliers' list has that the customers' has not. */
  protected readonly roleOptions = computed(() => cardRoleOptions(this.t, SUPPLIER_ROLES));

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
        params: (f, page): GetCounterpartiesParams => ({
          ...page,
          SearchTerm: f.searchTerm,
          Type: f.type,
          // The door decides whose cards are asked for; the suppliers' own filter narrows theirs.
          ...(this.kind() === 'supplier'
            ? { SuppliersOnly: true, Role: f.role }
            : { Role: 'Customer' as const }),
          City: f.city || undefined,
          TagIds: f.tagIds,
          BalanceState: f.balanceState,
          MarketingConsent: f.marketingConsent,
        }),
        // Suppressed because the template renders the failure inline — otherwise one failed page
        // reaches the user twice.
        fetch: (params) => this.api.getCounterparties(params, suppressErrors()),
      });
  }

  /** What the current viewport renders: one page, or everything scrolled so far. */
  protected readonly rows = this.table.visibleItems;

  protected readonly isEmpty = this.table.isEmpty;

  protected openCounterparty(id: number): void {
    void this.router.navigate(['/counterparties', id]);
  }

  protected openCreate(): void {
    this.editingId.set(null);
    this.formVisible.set(true);
  }

  /**
   * The id, not the row: a `CounterpartyListItemDto` carries half of what the form writes, so the dialog
   * fetches the full card itself.
   */
  protected editCounterparty(id: number): void {
    this.editingId.set(id);
    this.formVisible.set(true);
  }

  /**
   * Delete is admin-only here, matching the card. The usual rejection — an unsettled current account
   * — comes back from the server named, and the error interceptor already reports it, so the helper
   * owns the dialog, the call and the toast and there is nothing to add.
   */
  protected deleteCounterparty(row: CounterpartyListItemDto): void {
    this.confirm.confirmDelete(() => this.api.deleteCounterparty(row.id), {
      message: this.t('counterparty.deleteConfirm', { name: row.fullName }),
      successMessage: this.t(this.wording().deleted),
      onSuccess: () => this.table.reload(),
    });
  }

  protected onSaved(): void {
    this.table.reload();
  }
}
