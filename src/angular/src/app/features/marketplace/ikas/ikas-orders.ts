import { CurrencyPipe, DatePipe, NgTemplateOutlet } from '@angular/common';
import {
  Component,
  computed,
  ElementRef,
  inject,
  input,
  linkedSignal,
  LOCALE_ID,
  signal,
  viewChild,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { disabled, form, maxLength } from '@angular/forms/signals';
import { IkasConnectionService } from '@core/api/ikas-connection/ikas-connection.service';
import { InvoicingService } from '@core/api/invoicing/invoicing.service';
import { MarketplaceIkasService } from '@core/api/marketplace-ikas/marketplace-ikas.service';
import { MarketplaceInvoicingService } from '@core/api/marketplace-invoicing/marketplace-invoicing.service';
import type {
  GetIkasOrderCountsParams,
  GetIkasOrdersParams,
  IkasOrderList,
  IkasOrderListItemDto,
  IkasSearchMatch,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { apiProblem, problemMessage } from '@core/interceptors/error/http-utils';
import { NavigationStore, SessionStore } from '@core/state';
import {
  InfiniteScroll,
  sameRequest,
  TableState,
  TableStateDirective,
  ViewportFit,
  type Criteria,
} from '@core/ui';
import { heldValue, valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import { PhonePipe } from '@shared/phone';
import { EmptyState, FilterPanel, InfiniteScrollFooter, LoadError, PageHeader } from '@shared/ui';
import {
  datePresetLabel,
  datePresetOptions,
  rangeOf,
  type DatePreset,
  type DayRange,
} from '@shared/utils/date-presets';
import { formatDay, isCompleteRange, type DateRange } from '@shared/utils/date-range';
import { addDays, format, subMonths } from 'date-fns';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { IconField } from 'primeng/iconfield';
import { InputIcon } from 'primeng/inputicon';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { IkasConnectDialog } from '@shared/ikas/ikas-connect-dialog/ikas-connect-dialog';
import {
  invoiceKindText,
  invoiceTag,
  notLiveSeverity,
  type InvoiceTag,
} from '@shared/invoicing/invoice-labels';
import {
  IKAS_PACKAGE_STATUSES,
  ikasLabel,
  orderTags,
  type IkasOrderTags,
} from '@shared/marketplace/ikas-labels';
import {
  IkasOrderDrawer,
  type OrderInvoiceMove,
} from '@shared/marketplace/ikas-order-drawer/ikas-order-drawer';
import { linkedOrderDrawer } from '@shared/marketplace/ikas-order-drawer/linked-order-drawer';
import { UnresolvedInvoices } from './unresolved-invoices/unresolved-invoices';
import { ClosedInvoices } from './closed-invoices/closed-invoices';
import { RECONNECT_CODES } from './ikas-problem';

/**
 * The window the list shows: a preset, or a range picked by hand — `[from, to]`. Typed as the range
 * picker types it; mid-pick it holds `[from, null]`, which `isComplete` reads as not yet a question.
 */
interface Period {
  preset: DatePreset;
  range: DateRange;
}

/** The ranges the range picker's bar sets in one tap — last year without paging back twelve months. */
type RangeShortcut = Extract<DatePreset, 'today' | 'month' | 'lastMonth' | 'year' | 'lastYear'>;

/** The part of the draft the table debounces — everything but the period. */
interface Filters {
  packageStatus: string | null;
  search: string;
}

/** What the form holds: the period, and the filters inside the panel. */
interface Draft extends Filters {
  period: Period;
}

/** What a search matched that the row does not otherwise show — the server says which field. */
interface SearchHint {
  readonly field: IkasSearchMatch;
  readonly value: string;
}

/** An order with its tags worked out once per fetch, not once per change detection. */
interface OrderRow extends IkasOrderTags {
  readonly order: IkasOrderListItemDto;
  /**
   * How the order is paid, in words — "Kapıda nakit" tells a courier who collects from a transfer not yet in,
   * which "Ödeme bekleniyor" does not. Null when ikas sent no payment.
   */
  readonly paymentMethod: string | null;
  /** Our invoice's state — the one KuyumSmart issued, in the tenant's current mode. */
  readonly invoiceTag: InvoiceTag | null;
  /**
   * Whether that invoice is an e-Arşiv or an e-Fatura, in words; null while the order has none, and for one
   * never sent from here (unissuable, or invoiced elsewhere), which has no kind to name.
   */
  readonly invoiceKind: string | null;
  /** What the search matched that the row does not show — the phone or the e-mail. */
  readonly hint: SearchHint | null;
}

function hintOf({
  matchedOn,
  customerPhone,
  customerEmail,
}: IkasOrderListItemDto): SearchHint | null {
  const value =
    matchedOn === 'Phone' ? customerPhone : matchedOn === 'Email' ? customerEmail : null;
  return matchedOn && value ? { field: matchedOn, value } : null;
}

/** The periods counted beside the picker. "Custom" has no count of its own: it is what the list shows. */
const COUNTED: readonly Exclude<DatePreset, 'custom'>[] = ['today', 'last3Days', 'week', 'month'];

/** A span of days as the counts endpoint reads it: the ISO 8601 interval `from/to`. */
const interval = ({ from, to }: DayRange): string => `${formatDay(from)}/${formatDay(to)}`;

/**
 * The tenant's ikas orders, read live from ikas — nothing about them is stored here.
 *
 * <p><b>The period is the list's tab, not one of its filters.</b> Picking one asks at once; the search
 * and the parcel state wait out `TableState`'s debounce, so a typed name is one question and not one per
 * key. "Clear" empties the filters and leaves the tab where it is. A hand-picked range is asked only once
 * both ends are in; until then the list keeps its last answer.</p>
 *
 * <p><b>The counts beside the periods are the lists they open.</b> They follow the parcel state the
 * list last applied, and the day — never the period they sit beside — so picking a period costs nothing
 * more, and each new question is asked once for every period. None is asked while a search is applied:
 * a search reads every day, and the picker is disabled. A failed count only hides the figures; the list
 * is what the screen is for.</p>
 *
 * <p>A table on a desk, two dense lines per order on a phone: an order is a number, a moment, a name, a
 * total and two states, and a table of that scrolls sideways at 375 px.</p>
 *
 * <p>The screens around the list — not connected, connected but refused — say what to do next in the
 * reader's role: the owner connects, everyone else is told who can.</p>
 */
@Component({
  selector: 'app-ikas-orders',
  imports: [
    ButtonDirective,
    Card,
    ClosedInvoices,
    CurrencyPipe,
    DatePicker,
    DatePipe,
    EmptyState,
    FilterPanel,
    FormsModule,
    FloatLabel,
    IconField,
    IkasConnectDialog,
    IkasOrderDrawer,
    InfiniteScroll,
    InfiniteScrollFooter,
    InputIcon,
    InputText,
    LoadError,
    Message,
    NgTemplateOutlet,
    PageHeader,
    PhonePipe,
    RouterLink,
    Select,
    SelectButton,
    SIGNAL_FORM,
    TableModule,
    TableStateDirective,
    Tag,
    UnresolvedInvoices,
    ViewportFit,
  ],
  providers: [TableState],
  templateUrl: './ikas-orders.html',
  host: { class: 'block' },
})
export class IkasOrders {
  /** The end of what the page draws: the table is fitted to the screen up to here ({@link ViewportFit}). */
  protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

  private readonly api = inject(MarketplaceIkasService);
  private readonly connectionApi = inject(IkasConnectionService);
  private readonly invoicingApi = inject(MarketplaceInvoicingService);
  private readonly invoicingSettingsApi = inject(InvoicingService);
  protected readonly orders = inject(TableState<IkasOrderListItemDto, IkasOrderList>);
  protected readonly nav = inject(NavigationStore);
  protected readonly t = injectT();

  /** Only the owner connects the store — the endpoint's policy; this decides which button is drawn. */
  protected readonly isOwner = inject(SessionStore).isTenantAdmin;

  // ── the connection ───────────────────────────────────────────────────────

  /** Suppressed: a failure here is drawn as the page's own load error, with its retry. */
  private readonly connectionResource = rxResource({
    stream: () => this.connectionApi.getIkasConnection(suppressErrors()),
  });

  protected readonly connection = valueOr(this.connectionResource, null);
  protected readonly connectionLoading = this.connectionResource.isLoading;
  protected readonly connectionFailed = computed(() => !!this.connectionResource.error());

  /**
   * The stored credentials cannot be used: this server cannot read them, or ikas has stopped
   * accepting them. The second is only learned by asking ikas, so it arrives as the list's error.
   */
  protected readonly needsReconnect = computed(
    () =>
      !!this.connection()?.requiresReconnect ||
      RECONNECT_CODES.has(apiProblem(this.orders.error())?.code ?? ''),
  );

  protected readonly ready = computed(
    () => !!this.connection()?.isConnected && !this.connection()?.requiresReconnect,
  );

  protected readonly connectOpen = signal(false);

  // ── invoicing ────────────────────────────────────────────────────────────

  /**
   * The tenant's invoicing mode, for the owner's banner — the endpoint is the owner's. Suppressed: the banner
   * is a reminder, and a list that cannot say it still lists the orders.
   */
  private readonly invoicingResource = rxResource({
    params: () => (this.isOwner() ? true : undefined),
    stream: () => this.invoicingSettingsApi.getInvoicingSettings(suppressErrors()),
  });

  private readonly invoicing = valueOr(this.invoicingResource, null);

  /** Invoices from here are not real ones — the demo, or PayFlex's test environment — and the owner is told so. */
  protected readonly invoicingNotLive = computed(() => {
    const mode = this.invoicing()?.mode;
    const severity = notLiveSeverity(mode);
    return mode && severity ? { mode, severity } : null;
  });

  // ── the question ─────────────────────────────────────────────────────────

  /** The last three days: the orders still being packed, and the ones a customer is calling about. */
  private static defaultPeriod(): Period {
    return { preset: 'last3Days', range: null };
  }

  private static noFilters(): Filters {
    return { packageStatus: null, search: '' };
  }

  private readonly draft = signal<Draft>({
    period: IkasOrders.defaultPeriod(),
    ...IkasOrders.noFilters(),
  });

  protected readonly filterForm = form(this.draft, (path) => {
    // The server's `SearchTerm` limit, held here so the box stops at it instead of a 400.
    maxLength(path.search, 100);
    // A search looks for an order whenever it was placed: the period it would not narrow is not offered.
    disabled(path.period, { when: () => this.searching() });
  });

  /** What the table debounces. Equal by value, so moving the period never restarts the debounce. */
  private readonly filters = computed<Filters>(
    () => ({ packageStatus: this.draft().packageStatus, search: this.draft().search }),
    { equal: sameRequest },
  );

  /**
   * The period the list asks for. Choosing "Aralık" with no dates yet, or with the first only, leaves
   * the last one standing — asking ikas for half a range would be a 400, and emptying the list while
   * the second date is picked would only make the reader wait twice.
   */
  private readonly period = linkedSignal<Period, Period>({
    source: () => this.draft().period,
    computation: (period, previous) =>
      IkasOrders.isComplete(period) || !previous ? period : previous.value,
  });

  /**
   * The day the periods count back from. A signal, so a refresh on a page left open overnight asks for
   * the new day's orders instead of yesterday's window.
   */
  private readonly today = signal(new Date());

  protected readonly presetOptions = computed(() =>
    datePresetOptions([...COUNTED, 'custom'] as const, this.t),
  );

  protected readonly statusOptions = computed(() =>
    IKAS_PACKAGE_STATUSES.map((value) => ({
      value,
      label: this.t(`marketplace.ikas.packageStatus.${value}`),
    })),
  );

  protected readonly isCustom = computed(() => this.draft().period.preset === 'custom');

  /**
   * The period the list shows, in words — beside the record count on a phone, where the period picker
   * lives inside the folded panel. The applied one, so a half-picked range never names days not asked.
   */
  protected readonly periodSummary = computed(() => {
    if (this.searching()) return this.t('marketplace.ikas.allDates');
    const { preset, range } = this.period();
    return preset === 'custom' && isCompleteRange(range)
      ? `${format(range[0], 'dd.MM.yyyy')} – ${format(range[1], 'dd.MM.yyyy')}`
      : datePresetLabel(preset, this.t);
  });

  protected readonly rangeShortcuts = computed(() =>
    datePresetOptions<RangeShortcut>(['today', 'month', 'lastMonth', 'year', 'lastYear'], this.t),
  );

  /**
   * The last day the picker offers while a range is half picked: 365 days on from its first, the
   * server's limit (`IkasOrderFilterRules.MaxDays` — the range must span fewer than 366). Picked
   * out of reach rather than refused after the fact.
   */
  protected readonly lastPickable = computed(() => {
    const [from, to] = this.draft().period.range ?? [];
    return from && !to ? addDays(from, 365) : null;
  });

  /**
   * The month the empty picker opens on. Two months side by side end on this one rather than start on
   * it — orders are in the past, and a calendar opening on next month shows nothing to pick.
   */
  protected readonly pickerOpensOn = computed(() =>
    this.nav.isMobile() ? this.today() : subMonths(this.today(), 1),
  );

  /** A hand-picked window needs both ends before it is a question; the picker keeps them in order. */
  private static isComplete({ preset, range }: Period): boolean {
    return preset !== 'custom' || isCompleteRange(range);
  }

  private static rangeOf({ preset, range }: Period, today: Date): DayRange {
    return rangeOf(preset, today, { from: range?.[0] ?? today, to: range?.[1] ?? today });
  }

  // ── the list ─────────────────────────────────────────────────────────────

  constructor() {
    // The phone's list scrolls, the desk's table pages — the customer list's arrangement. `first` is
    // linked to the whole query, so switching between them starts from page one.
    this.orders
      .withInfiniteScroll(() => this.nav.isMobile())
      .withPageSize(25)
      .connectSource({
        criteria: this.filters,
        clear: () => this.draft.update((draft) => ({ ...draft, ...IkasOrders.noFilters() })),
        // An order number is four digits; one is a question about most of the tenant's orders.
        minLength: 2,
        params: (f, page): GetIkasOrdersParams | undefined => {
          if (!this.ready()) return undefined;
          const searchTerm = f.search;
          // A search reads every day the tenant has: the days are not sent, nor asked of again as they move.
          const range = searchTerm ? undefined : IkasOrders.rangeOf(this.period(), this.today());
          return {
            ...page,
            From: range && formatDay(range.from),
            To: range && formatDay(range.to),
            PackageStatus: f.packageStatus,
            SearchTerm: searchTerm,
          };
        },
        // Suppressed: the list draws its own failure — a reconnect panel or a load error with a retry.
        fetch: (params) => this.api.getIkasOrders(params, suppressErrors()),
      });
  }

  /**
   * The filters the list was last asked with — debounced, a too-short search held back. Read by the
   * counts, so they never run ahead of the list they sit beside.
   */
  private readonly applied = computed(() => this.orders.appliedCriteria() as Criteria<Filters>);

  /**
   * The list was asked with a search: it holds every day's orders that match, and the periods — the picker,
   * their counts, their name beside the record count — say nothing about it.
   */
  protected readonly searching = computed(() => !!this.applied().search?.trim());

  /**
   * What the drawer read of an order's invoice after moving it, laid over the order's row — wherever the
   * list holds it, a page the phone scrolled past included. An entry goes as soon as a page holding the
   * order arrives: that page read it afresh.
   */
  private readonly invoiceMoves = linkedSignal<
    IkasOrderList | undefined,
    ReadonlyMap<string, Pick<IkasOrderListItemDto, 'invoice' | 'invoiceCount'>>
  >({
    source: this.orders.page,
    computation: (page, previous) => {
      const moves = new Map(previous?.value);
      for (const order of page?.items ?? []) moves.delete(order.id);
      return moves;
    },
  });

  protected readonly rows = computed<OrderRow[]>(() => {
    const moves = this.invoiceMoves();
    return this.orders.visibleItems().map((listed) => {
      const order = { ...listed, ...moves.get(listed.id) };
      return {
        order,
        ...orderTags(order, this.t),
        paymentMethod: order.paymentMethod
          ? ikasLabel('paymentMethod', order.paymentMethod, this.t)
          : null,
        invoiceTag: invoiceTag(order.invoice ?? null, this.t),
        invoiceKind: invoiceKindText(order.invoice, this.t),
        hint: hintOf(order),
      };
    });
  });

  /**
   * A page that failed for a reason other than the credentials — those get their own panel. The phone's
   * first page, or any page of the desk's table, which is the whole view; a page the phone scrolled to
   * keeps the rows above it and offers its retry in the list's footer.
   */
  protected readonly listFailure = computed(() =>
    this.orders.viewFailed() && !this.needsReconnect()
      ? problemMessage(this.orders.error(), this.t('marketplace.ikas.loadFailed'))
      : null,
  );

  /**
   * Set when the list's search matched more orders than the pages it may read — the oldest are not listed,
   * and the screen says so rather than look complete. Read off the page on screen, so it goes with it.
   */
  protected readonly searchScanLimit = computed(() => this.orders.page()?.searchScanLimit ?? null);

  /**
   * `?order=` — an order to open as the page opens: what a notification links to. Bound by the router
   * (`withComponentInputBinding`).
   */
  readonly order = input<string>();

  protected readonly drawer = linkedOrderDrawer(this.order);

  // ── the owner's other two lists ──────────────────────────────────────────

  /**
   * Which list the owner reads: the orders; the ones left without an invoice; the invoiced ones ikas
   * cancelled or refunded since.
   */
  protected readonly view = signal<'orders' | 'unresolved' | 'closed'>('orders');

  /** The lists behind the other two tabs, while one is on screen. Each reads its own pages. */
  private readonly unresolvedList = viewChild(UnresolvedInvoices);
  private readonly closedList = viewChild(ClosedInvoices);

  /**
   * Bumped whenever an invoice moves — in the drawer, or by a row's "Hallettim". Part of the counts' `params`
   * rather than a `reload()` call, which is a no-op while a load is in flight — a change made then would
   * leave a count as it was before it.
   */
  private readonly countReloads = signal(0);

  /**
   * The question both counts ask: one row, the count is in the page. The owner's — the endpoints are theirs —
   * and only once the store is connected. Every row, not the tab's filters: the label counts what is left.
   */
  private readonly tabCountQuestion = computed(() =>
    this.isOwner() && this.ready() ? { reload: this.countReloads() } : undefined,
  );

  /**
   * Suppressed, both: a count that cannot be read only leaves the label without one, and the list behind the
   * tab says why when it is opened.
   */
  private readonly unresolvedCountResource = rxResource({
    params: () => this.tabCountQuestion(),
    stream: () => this.invoicingApi.getUnresolvedOrderInvoices({ PageSize: 1 }, suppressErrors()),
  });

  private readonly closedCountResource = rxResource({
    params: () => this.tabCountQuestion(),
    stream: () => this.invoicingApi.getClosedOrderInvoices({ PageSize: 1 }, suppressErrors()),
  });

  /** Held through the next count, so a label does not drop its figure and snap back on every move. */
  private readonly unresolvedCountPage = heldValue(this.unresolvedCountResource);
  private readonly closedCountPage = heldValue(this.closedCountResource);

  protected readonly viewOptions = computed(() => [
    { label: this.t('invoicing.unresolved.orders'), value: 'orders' },
    {
      label: this.tabLabel('invoicing.unresolved', this.unresolvedCountPage()?.totalCount),
      value: 'unresolved',
    },
    {
      label: this.tabLabel('invoicing.closed', this.closedCountPage()?.totalCount),
      value: 'closed',
    },
  ]);

  /** A tab's name with its count — "0" is news too: nothing is left. A count not read is left off, not shown as 0. */
  private tabLabel(
    list: 'invoicing.unresolved' | 'invoicing.closed',
    count: number | undefined,
  ): string {
    return count === undefined ? this.t(`${list}.label`) : this.t(`${list}.title`, { count });
  }

  /**
   * The drawer's command on an order's invoice was answered: the two lists read from our own records, and their
   * counts, ask again at once — what they show moved with the answer, and needs nothing from ikas. A "Hallettim"
   * leaves İptal / İade as it is pressed, not once the drawer has read the order back.
   */
  protected invoiceRecorded(): void {
    this.countReloads.update((n) => n + 1);
    this.unresolvedList()?.reload();
    this.closedList()?.reload();
  }

  /**
   * The drawer read the order again after its invoice moved: its Siparişler row, from that order — or, when it could
   * not be read, the list asked again from the top. The other two lists already moved ({@link invoiceRecorded}).
   */
  protected invoiceMoved({ orderId, order }: OrderInvoiceMove): void {
    if (order) {
      const move = { invoice: order.invoice ?? null, invoiceCount: order.invoices.length };
      this.invoiceMoves.update((moves) => new Map(moves).set(orderId, move));
    } else {
      this.orders.refresh();
    }
  }

  /** A row's "Hallettim" took it off its list, which asked itself again; its tab's count follows. */
  protected closureHandled(): void {
    this.countReloads.update((n) => n + 1);
  }

  // ── the counts ───────────────────────────────────────────────────────────

  /**
   * The question the counts answer: every counted period, under the filters the list last applied —
   * read off the table, so they move when it moves and never on a keystroke.
   */
  private readonly countQuestion = computed<GetIkasOrderCountsParams | undefined>(
    () => {
      // While searching the periods are not offered, so there is nothing to count for them.
      if (!this.ready() || this.searching()) return undefined;
      const f = this.applied();
      const today = this.today();
      return {
        Periods: COUNTED.map((preset) => interval(rangeOf(preset, today))),
        PackageStatus: f.packageStatus,
      };
    },
    { equal: sameRequest },
  );

  /**
   * No load error of its own: a count that fails only hides the figures, so it is suppressed. Asked
   * again with the list whenever the list is asked again — its refresh, its retry, a reconnect —
   * through the table's `reloads`, so no path that refreshes one can leave the other stale.
   */
  private readonly countsResource = rxResource({
    params: () => {
      const question = this.countQuestion();
      return question && { question, reload: this.orders.reloads() };
    },
    stream: ({ params }) => this.api.getIkasOrderCounts(params.question, suppressErrors()),
  });

  /** Held through the next request — figures that blank and snap back on every search read as a flicker. */
  private readonly heldCounts = heldValue(this.countsResource);

  private readonly figure = new Intl.NumberFormat(inject(LOCALE_ID));

  /**
   * Each counted period's figure as the picker prints it, keyed by preset. Dropped on a failure, which
   * leaves the bare labels. String-keyed because the picker's item template hands its option over
   * untyped.
   */
  protected readonly counts = computed<Readonly<Record<string, string | undefined>>>(() => {
    const periods = this.heldCounts()?.periods;
    return Object.fromEntries(
      COUNTED.map((preset, i) => {
        const period = periods?.[i];
        return [preset, period && this.figure.format(period.count)];
      }),
    );
  });

  // ── commands ─────────────────────────────────────────────────────────────

  /**
   * A whole range from the picker's bar, in one tap — "Geçen yıl" instead of twelve presses of the
   * previous-month arrow. It is a hand-picked range like any other, so the dates stay on show.
   */
  protected pickRange(shortcut: RangeShortcut, picker?: DatePicker): void {
    const { from, to } = rangeOf(shortcut, new Date());
    this.draft.update((draft) => ({ ...draft, period: { preset: 'custom', range: [from, to] } }));
    picker?.hideOverlay();
  }

  /**
   * After the panel's refresh, which asks the list and so the counts again: today too, should the page
   * have stayed open past midnight.
   */
  protected onRefreshed(): void {
    this.today.set(new Date());
  }

  protected retryConnection(): void {
    this.connectionResource.reload();
  }

  /**
   * Read the connection again; the list follows it. A replaced connection is ready already, so the
   * list is asked again at once, with it. A new one is asked the moment it reads as ready, and a
   * forgotten one must not be asked at all — it would only come back "not connected".
   */
  protected connectionChanged(change: 'connected' | 'disconnected'): void {
    this.connectionResource.reload();
    if (change === 'connected' && this.ready()) this.orders.reload();
  }
}
