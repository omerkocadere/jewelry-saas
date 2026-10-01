import { CurrencyPipe, DatePipe, DecimalPipe, NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form, maxLength } from '@angular/forms/signals';
import { MarketplaceIkasService } from '@core/api/marketplace-ikas/marketplace-ikas.service';
import type {
  GetIkasOrderCountsParams,
  GetIkasOrdersParams,
  IkasOrderCountsDto,
  IkasOrderListItemDto,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { NavigationStore, SessionStore } from '@core/state';
import { InfiniteScroll, TableState, TableStateDirective, type Criteria } from '@core/ui';
import { SIGNAL_FORM } from '@shared/forms';
import { PhonePipe } from '@shared/phone';
import { EmptyState, FilterPanel, InfiniteScrollFooter, LoadError, PageHeader } from '@shared/ui';
import {
  datePresetOptions,
  rangeOf,
  type DatePreset,
  type DayRange,
} from '@shared/utils/date-presets';
import { formatDay } from '@shared/utils/date-range';
import { addDays, format, subMonths } from 'date-fns';
import { tap } from 'rxjs';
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
import { IkasConnectDialog } from './ikas-connect-dialog/ikas-connect-dialog';
import { IKAS_PACKAGE_STATUSES, orderTags, type IkasOrderTags } from './ikas-labels';
import { IkasOrderDrawer } from './ikas-order-drawer/ikas-order-drawer';
import { ikasProblem, ikasProblemMessage, RECONNECT_CODES } from './ikas-problem';
import { searchHint, type SearchHint } from './ikas-search-hint';

/**
 * The window the list shows: a preset, or a range picked by hand — `[from, to]`. Typed as the range
 * picker types it; mid-pick it holds `[from, null]`, which `isComplete` reads as not yet a question.
 */
interface Period {
  preset: DatePreset;
  range: Date[] | null;
}

/** The ranges the range picker's bar sets in one tap — last year without paging back twelve months. */
type RangeShortcut = Extract<DatePreset, 'today' | 'month' | 'lastMonth' | 'year' | 'lastYear'>;

/** What the form holds: the period, and the filters inside the panel. */
interface Draft {
  period: Period;
  packageStatus: string | null;
  search: string;
}

/** The part of the draft the table debounces — everything but the period. */
interface Filters {
  packageStatus: string | null;
  search: string;
}

/** An order with its tags worked out once per fetch, not once per change detection. */
interface OrderRow extends IkasOrderTags {
  readonly order: IkasOrderListItemDto;
  /** What the search matched that the row does not show — the phone or the e-mail. */
  readonly hint: SearchHint | null;
}

/** The periods counted beside the picker. "Custom" has no count of its own: it is what the list shows. */
const COUNTED: readonly Exclude<DatePreset, 'custom'>[] = ['today', 'last3Days', 'week', 'month'];

/** A span of days as the counts endpoint reads it: the ISO 8601 interval `from/to`. */
const interval = ({ from, to }: DayRange): string => `${formatDay(from)}/${formatDay(to)}`;

const sameQuestion = <T>(a: T, b: T): boolean => JSON.stringify(a) === JSON.stringify(b);

/**
 * The shop's ikas orders, read live from ikas — nothing about them is stored here.
 *
 * <p><b>The period is the list's tab, not one of its filters.</b> Picking one asks at once; the search
 * and the parcel state wait out `TableState`'s debounce, so a typed name is one question and not one per
 * key. "Clear" empties the filters and leaves the tab where it is. A hand-picked range is asked only once
 * both ends are in; until then the list keeps its last answer.</p>
 *
 * <p><b>The counts beside the periods are the lists they open.</b> They follow the search and the parcel
 * state the list last applied, and the day — never the period they sit beside — so picking a period
 * costs nothing more, and each new question is one more call to ikas, which counts every period in one.
 * A failed count only hides the figures; the list is what the screen is for.</p>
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
    CurrencyPipe,
    DatePicker,
    DatePipe,
    DecimalPipe,
    EmptyState,
    FilterPanel,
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
    Select,
    SelectButton,
    SIGNAL_FORM,
    TableModule,
    TableStateDirective,
    Tag,
  ],
  providers: [TableState],
  templateUrl: './ikas-orders.html',
})
export class IkasOrders {
  private readonly api = inject(MarketplaceIkasService);
  protected readonly orders = inject(TableState<IkasOrderListItemDto>);
  protected readonly nav = inject(NavigationStore);
  protected readonly t = injectT();

  /** Only the owner connects the store — the endpoint's policy; this decides which button is drawn. */
  protected readonly isOwner = inject(SessionStore).isTenantAdmin;

  // ── the connection ───────────────────────────────────────────────────────

  /** Suppressed: a failure here is drawn as the page's own load error, with its retry. */
  private readonly connectionResource = rxResource({
    stream: () => this.api.getIkasConnection(suppressErrors()),
  });

  protected readonly connection = computed(() =>
    this.connectionResource.hasValue() ? this.connectionResource.value() : null,
  );
  protected readonly connectionLoading = this.connectionResource.isLoading;
  protected readonly connectionFailed = computed(() => !!this.connectionResource.error());

  /**
   * The stored credentials cannot be used: this server cannot read them, or ikas has stopped
   * accepting them. The second is only learned by asking ikas, so it arrives as the list's error.
   */
  protected readonly needsReconnect = computed(
    () =>
      !!this.connection()?.requiresReconnect ||
      RECONNECT_CODES.has(ikasProblem(this.orders.error())?.code ?? ''),
  );

  protected readonly ready = computed(
    () => !!this.connection()?.isConnected && !this.connection()?.requiresReconnect,
  );

  protected readonly connectOpen = signal(false);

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

  protected readonly filterForm = form(
    this.draft,
    // The server's `SearchTerm` limit, held here so the box stops at it instead of a 400.
    (path) => maxLength(path.search, 100),
  );

  /** What the table debounces. Equal by value, so moving the period never restarts the debounce. */
  private readonly filters = computed<Filters>(
    () => ({ packageStatus: this.draft().packageStatus, search: this.draft().search }),
    { equal: sameQuestion },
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
    datePresetOptions(['today', 'last3Days', 'week', 'month', 'custom'] as const, this.t),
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
    const { preset, range } = this.period();
    const [from, to] = range ?? [];
    return preset === 'custom' && from && to
      ? `${format(from, 'dd.MM.yyyy')} – ${format(to, 'dd.MM.yyyy')}`
      : this.t(`datePreset.${preset}`);
  });

  protected readonly rangeShortcuts = computed(() =>
    datePresetOptions<RangeShortcut>(['today', 'month', 'lastMonth', 'year', 'lastYear'], this.t),
  );

  /**
   * The last day the picker offers while a range is half picked: 365 days on from its first, the
   * server's limit (`GetIkasOrdersQueryValidator.MaxDays` — the range must span fewer than 366). Picked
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
    return preset !== 'custom' || (!!range?.[0] && !!range?.[1]);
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
        // An order number is four digits; one is a question about most of the shop's orders.
        minLength: 2,
        params: (f, page): GetIkasOrdersParams | undefined => {
          if (!this.ready()) return undefined;
          const range = IkasOrders.rangeOf(this.period(), this.today());
          return {
            ...page,
            From: formatDay(range.from),
            To: formatDay(range.to),
            PackageStatus: f.packageStatus,
            SearchTerm: f.search?.trim() || undefined,
          };
        },
        // Suppressed: the list draws its own failure — a reconnect panel or a load error with a retry.
        // The scan limit is read off each answer as it lands: it belongs to the list on screen.
        fetch: (params) =>
          this.api
            .getIkasOrders(params, suppressErrors())
            .pipe(tap((list) => this.searchScanLimit.set(list.searchScanLimit))),
      });
  }

  /**
   * The filters the list was last asked with — debounced, a too-short search held back. Read by the
   * row hints and the counts, so neither runs ahead of the list it sits beside.
   */
  private readonly applied = computed(() => this.orders.appliedCriteria() as Criteria<Filters>);

  protected readonly rows = computed<OrderRow[]>(() =>
    this.orders.visibleItems().map((order) => ({
      order,
      ...orderTags(order, this.t),
      hint: searchHint(order, this.applied().search),
    })),
  );

  /** A first page that failed for a reason other than the credentials — those get their own panel. */
  protected readonly listFailure = computed(() =>
    this.orders.status() === 'error' && !this.orders.loadMoreError() && !this.needsReconnect()
      ? ikasProblemMessage(this.orders.error(), this.t('marketplace.ikas.loadFailed'))
      : null,
  );

  /**
   * Set when the list's search matched more orders than the pages it may read — the oldest are not listed,
   * and the screen says so rather than look complete.
   */
  protected readonly searchScanLimit = signal<number | null>(null);

  /** The order open in the drawer. */
  protected readonly openOrderId = signal<string | null>(null);

  // ── the counts ───────────────────────────────────────────────────────────

  /**
   * The question the counts answer: every counted period, under the filters the list last applied —
   * read off the table, so they move when it moves and never on a keystroke.
   */
  private readonly countQuestion = computed<GetIkasOrderCountsParams | undefined>(
    () => {
      if (!this.ready()) return undefined;
      const f = this.applied();
      const today = this.today();
      return {
        Periods: COUNTED.map((preset) =>
          interval(rangeOf(preset, today, { from: today, to: today })),
        ),
        PackageStatus: f.packageStatus,
        SearchTerm: f.search?.trim() || undefined,
      };
    },
    { equal: sameQuestion },
  );

  /** No load error of its own: a count that fails only hides the figures, so it is suppressed. */
  private readonly countsResource = rxResource({
    params: () => this.countQuestion(),
    stream: ({ params }) => this.api.getIkasOrderCounts(params, suppressErrors()),
  });

  /**
   * Each counted period's figure, keyed by preset, and whether they are a floor — a search broader than
   * the pages a search may read counts only what it read, and the picker shows "61+". Held through the next request —
   * figures that blank and snap back on every search read as a flicker — and dropped on a failure, which
   * leaves the bare labels. String-keyed because the picker's item template hands its option over untyped.
   */
  protected readonly counts = linkedSignal<
    { loading: boolean; value: IkasOrderCountsDto | undefined },
    { figures: Readonly<Record<string, number | undefined>>; floor: boolean }
  >({
    source: () => ({
      loading: this.countsResource.isLoading(),
      value: this.countsResource.hasValue() ? this.countsResource.value() : undefined,
    }),
    computation: ({ loading, value }, previous) => {
      if (loading) return previous?.value ?? { figures: {}, floor: false };
      return {
        figures: Object.fromEntries(COUNTED.map((preset, i) => [preset, value?.counts[i]])),
        floor: value?.searchScanLimit != null,
      };
    },
  });

  // ── commands ─────────────────────────────────────────────────────────────

  /**
   * A whole range from the picker's bar, in one tap — "Geçen yıl" instead of twelve presses of the
   * previous-month arrow. It is a hand-picked range like any other, so the dates stay on show.
   */
  protected pickRange(shortcut: RangeShortcut, picker?: DatePicker): void {
    const today = new Date();
    const { from, to } = rangeOf(shortcut, today, { from: today, to: today });
    this.draft.update((draft) => ({ ...draft, period: { preset: 'custom', range: [from, to] } }));
    picker?.hideOverlay();
  }

  /** After the panel's refresh: the counts too — and today, should the page have stayed open past midnight. */
  protected onRefreshed(): void {
    this.today.set(new Date());
    this.countsResource.reload();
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
    if (change === 'connected' && this.ready()) {
      this.orders.reload();
      this.countsResource.reload();
    }
  }
}
