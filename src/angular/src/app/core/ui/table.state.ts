import {
  computed,
  DestroyRef,
  debounced,
  inject,
  Injector,
  linkedSignal,
  Resource,
  Service,
  Signal,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { isFilterValueActive } from '@core/utils/form.utils';
import { heldValue } from '@core/utils/resource-value';
import { SortEvent } from 'primeng/api';
import { Table } from 'primeng/table';
import { Observable } from 'rxjs';

/** The paging fields every generated `Get*Params` type has. */
export interface PageParams {
  PageNumber: number;
  PageSize: number;
  OrderBy?: string;
}

/** What this state reads from a paginated response. Every `PaginatedListOf*` fits. */
export interface Page<T> {
  items: T[];
  totalCount: number;
  pageNumber: number;
  hasNextPage: boolean;
}

/** Criteria with empty values stripped, to match the generated params' optional fields. */
export type Criteria<T> = { [K in keyof T]: Exclude<T[K], null> | undefined };

/**
 * How a table fetches — the two halves of `rxResource({ params, stream })`.
 *
 * `params` runs in a reactive computed, so any signal you read there is tracked and refetches on
 * change. Return `undefined` to fetch nothing. `fetch` just calls the generated method.
 *
 * Annotate the `params` return type (`(f, page): GetProductsParams => …`) — that is what
 * type-checks the keys against the API contract.
 */
export interface TableSource<TDto, TParams, TCriteria, TPage extends Page<TDto> = Page<TDto>> {
  /** Filter values. Debounced, and emptied keys dropped, before they reach `params`. */
  criteria?: Signal<TCriteria>;
  /**
   * How long a typed change waits before it is asked. Default 300ms. A pick — from a list, the
   * calendar, a switch — is asked at once; see {@link TableState.watchTyping}.
   */
  debounceMs?: number;
  /** Skip the request while a text field is shorter than this, and warn instead. 0 disables. */
  minLength?: number;
  /**
   * Put the filters back to their defaults. Called by `reset()` — the "clear filters" button.
   * `criteria` is read-only here, so whoever owns it has to be the one to clear it.
   */
  clear?: () => void;
  /**
   * The sort keys whose first click sorts highest-first — a count, a sum, a date: "the most" and "the latest" are
   * what is looked for. Every other column starts lowest-first, PrimeNG's way. See {@link TableState.onSort}.
   */
  descendingFirst?: readonly string[];
  params: (criteria: Criteria<TCriteria>, page: PageParams) => TParams | undefined;
  fetch: (params: NoInfer<TParams>) => Observable<TPage>;
}

const DEFAULT_DEBOUNCE_MS = 300;
const DEFAULT_PAGE_SIZE = 10;

/**
 * The paging argument `#query` hands to `params`: a constant, so what comes back varies only with
 * *what* is being queried. Holding `OrderBy` and `PageSize` still is the point — PrimeNG already
 * resets the page on sort (`resetPageOnSort`, on by default), and rows-per-page is not a change of
 * question. These values are never sent anywhere.
 */
const FIXED_PAGE: PageParams = { PageNumber: 1, PageSize: 1 };

/**
 * One definition of "no filter", shared by the comparison, by what gets sent, and — through
 * `isFilterValueActive` — by the badge count. Written separately it drifted on `[]`: the badge
 * counted a cleared multiselect as unset while the request still carried it.
 */
const isEmpty = (value: unknown): boolean => !isFilterValueActive(value);

/**
 * Treat `null`, `undefined` and `''` alike, so typing then clearing a field does not refetch — and a
 * text by its trimmed self, so a space typed after a word does not either.
 */
function normalizeForCompare(value: unknown): unknown {
  if (isEmpty(value)) return undefined;
  if (typeof value === 'string') return value.trim();
  if (Array.isArray(value)) return value.map(normalizeForCompare);
  if (value && typeof value === 'object' && !(value instanceof Date)) {
    return Object.fromEntries(
      Object.entries(value).map(([key, val]) => [key, normalizeForCompare(val)]),
    );
  }
  return value;
}

/**
 * Whether two requests ask the same thing — by value, `null`, `undefined` and `''` alike. How this
 * state decides a refetch is due, and exported for whatever beside the table asks the same question
 * (the counts beside a period picker), so the two never disagree about whether it changed.
 */
export const sameRequest = <T>(a: T, b: T): boolean =>
  JSON.stringify(normalizeForCompare(a)) === JSON.stringify(normalizeForCompare(b));

/**
 * Turns an empty value into `undefined` and trims a text, so callers can write `f.categoryId`
 * instead of `f.categoryId ?? undefined` — and `f.search` instead of `f.search?.trim() || undefined`
 * — at every key, and {@link Criteria} is true at runtime. A text of spaces only is empty.
 *
 * `undefined` and not `null`, because that is the only one the generated client drops before the
 * wire — `null` and `''` both reach the query string as an empty value. `null` comes from the
 * widgets (PrimeNG's clear button writes it into the control: `primeng-select.mjs` →
 * `updateModel(multiple ? [] : null)`), `''` from clearing a text input, and both mean the same
 * thing: no filter.
 *
 * Shallow on purpose — filter values are flat, and a `Date` or a multiselect's array must be
 * handed on untouched.
 *
 * Exported for anything that has to build the same query outside the table, such as an export.
 */
export function stripEmpty<T extends object>(values: T): Criteria<T> {
  return Object.fromEntries(
    Object.entries(values).map(([key, value]) => [key, sendable(value)]),
  ) as Criteria<T>;
}

/** A filter value as it goes out: empty as `undefined`, a text trimmed — every list's search box at once. */
function sendable(value: unknown): unknown {
  if (isEmpty(value)) return undefined;
  return typeof value === 'string' ? value.trim() : value;
}

function hasTooShortText(values: object, minLength: number): boolean {
  if (minLength <= 0) return false;
  return Object.values(values).some(
    (value) =>
      typeof value === 'string' && value.trim().length > 0 && value.trim().length < minLength,
  );
}

function countActive(values: object, minLength: number): number {
  const min = Math.max(minLength, 1);
  return Object.values(values).filter(
    (value) =>
      isFilterValueActive(value) && (typeof value !== 'string' || value.trim().length >= min),
  ).length;
}

/** The generics only matter at the `connectSource` call, so the stored source erases them. */
type ErasedSource<TDto, TPage extends Page<TDto>> = TableSource<
  TDto,
  unknown,
  Record<string, unknown>,
  TPage
>;

/**
 * Lazy table state for PrimeNG: paging, sorting, debounced filtering, selection.
 *
 * One `rxResource` reads all of it. Its `params` calls your `params` function, so signals you read
 * there are tracked too — narrowing by a route id, a tab or a view-mode signal needs neither a
 * manual refetch nor a manual page reset; see {@link TableState.first}.
 *
 * Uses the generated service methods, not the generated `get*Resource()` helpers: those own their
 * params signal, and a resource can only skip a request when `params` itself returns `undefined`.
 * A table that must not fetch until a tenant is picked cannot say that through them.
 *
 * @example
 * ```ts
 * // providers: [TableState]
 * readonly table = inject(TableState<TenantDto>);
 * // A response that carries more than the page — read it off `page()`:
 * readonly orders = inject(TableState<IkasOrderListItemDto, IkasOrderList>);
 *
 * // The Signal Forms model *is* the criteria — `connectSource` takes a plain Signal, no bridge.
 * // A factory, not a constant: `clear` hands the result straight to the model, so a shared object
 * // would let one screen's cleared arrays alias the next one's.
 * private static defaults() { return { searchTerm: null as string | null }; }
 * private readonly criteria = signal(Tenants.defaults());
 * protected readonly filterForm = form(this.criteria);   // a filter form has no validators
 *
 * constructor() {
 *   this.table.connectSource({
 *     criteria: this.criteria,
 *     clear: () => this.criteria.set(Tenants.defaults()),
 *     params: (f, page): GetAllTenantsParams => ({ ...page, SearchTerm: f.searchTerm }),
 *     fetch: (params) => this.tenants.getAllTenants(params),
 *   });
 * }
 * ```
 *
 * Template — `first` and `rows` are PrimeNG `model()` inputs, so they bind two-way and PrimeNG
 * writes paging back here itself. `onLazyLoad` is not used.
 *
 * ```html
 * <p-table [appTableState]="table" [value]="table.items()" [lazy]="true" [paginator]="true"
 *          [(first)]="table.first" [(rows)]="table.pageSize"
 *          [totalRecords]="table.totalCount()" [loading]="table.status() === 'loading'"
 *          (onSort)="table.onSort($event)">
 * ```
 */
@Service({ autoProvided: false })
export class TableState<TDto, TPage extends Page<TDto> = Page<TDto>> {
  readonly #injector = inject(Injector);

  // ── wiring: set once by connectSource / with* / attachTable ──────────────

  readonly #source = signal<ErasedSource<TDto, TPage> | null>(null);

  /**
   * The consumer renders {@link accumulatedItems} rather than {@link items}. Set by
   * {@link withInfiniteScroll}.
   *
   * <p>Held in a signal, not a plain field, because {@link visibleItems} reads it inside a
   * `computed`: a bare field assigned after that computed's first read would leave it cached against
   * the old predicate with nothing to invalidate it.</p>
   */
  readonly #infiniteScroll = signal<() => boolean>(() => false);

  #idSelector: (item: TDto) => string | number = (item) =>
    (item as Record<string, unknown>)['id'] as string | number;

  #tableRef?: Table;

  // ── what is being asked for ──────────────────────────────────────────────

  /** Whether the filter boxes are listened to, and when one was last typed into — a change that comes
   *  within the debounce of it was typed. A time, not a flag: a keystroke that changes nothing (Backspace
   *  in an empty box) must not hold up a pick made later.
   *  Plain fields: only the debounce's own effect reads them, right after the event that set them. */
  #hearsTyping = false;
  #typedAt = Number.NEGATIVE_INFINITY;

  /** Set by `connectSource`. `debounced()` resolves its first value immediately, so the initial
   * load carries a pre-seeded form's values rather than waiting out the debounce. */
  readonly #debouncedCriteria = signal<Resource<Record<string, unknown>> | null>(null);
  /**
   * The debounced criteria, or nothing before {@link connectSource} has run.
   *
   * <p>Guarded on `hasValue()` rather than `value() ?? {}`. `debounced()` wraps a plain signal with
   * no loader behind it, so it cannot reach the error state and the fallback would in fact be
   * reachable here — but that is a fact about one Angular helper, not about `Resource`, and the
   * field is typed as the latter. Reading it the way every other resource in the app is read costs
   * nothing and spares the next reader from having to know the exception.</p>
   */
  readonly #debouncedValues = computed(() => {
    const criteria = this.#debouncedCriteria();

    return criteria?.hasValue() ? criteria.value() : {};
  });

  /** So FilterPanel can name the threshold in its message. Read off the source rather than copied
   *  out of it, so the two cannot disagree. */
  readonly minLengthValue = computed(() => this.#source()?.minLength ?? 0);

  /** A text filter is non-empty but below `minLength`. FilterPanel shows a chip for this. */
  readonly shortCriteriaWarning = computed(() =>
    hasTooShortText(this.#debouncedValues(), this.minLengthValue()),
  );

  /** How many filters are set. Reads the undebounced source so the badge updates instantly. */
  readonly activeFilterCount = computed(() => {
    const criteria = this.#source()?.criteria;
    return criteria ? countActive(criteria(), this.minLengthValue()) : 0;
  });

  /**
   * Criteria as sent to the API: debounced, with empty keys dropped. Holds the last applied values
   * while a text filter is below `minLength`, so the list stays put instead of emptying.
   *
   * `equal` because the computation reads `minLengthValue` too, and that must not re-run this into
   * a new object — {@link #query} is rebuilt, and `first` reset, whenever this changes.
   */
  readonly #criteria = linkedSignal<Record<string, unknown>, Record<string, unknown>>({
    source: this.#debouncedValues,
    computation: (values, previous) =>
      hasTooShortText(values, this.minLengthValue()) ? (previous?.value ?? {}) : stripEmpty(values),
    equal: sameRequest,
  });

  /**
   * The filters the last request applied — debounced, a too-short text held back, emptied keys
   * dropped. For whatever else on the screen must ask the same question as the table, such as the
   * counts beside a period picker, so it moves when the table does and never on a keystroke.
   *
   * Keyed as the screen's own criteria; the screen narrows it to its `Criteria<…>` type, which this
   * state erased at {@link connectSource}.
   */
  readonly appliedCriteria: Signal<Readonly<Record<string, unknown>>> = this.#criteria.asReadonly();

  /**
   * The request with its paging held still: every filter, plus every signal `params` reads on its
   * own — a tab, a view mode, a route id. In other words, *what* is being asked for, never which
   * page of it.
   *
   * {@link first} links to this rather than to the criteria alone, so narrowing the result set
   * always starts back at page one and no screen has to remember to say so. Nothing here reads the
   * response, so linking the offset to it closes no cycle.
   */
  readonly #query = computed(
    () => this.#source()?.params(this.#criteria() as Criteria<Record<string, unknown>>, FIXED_PAGE),
    { equal: sameRequest },
  );

  // ── which page of it ─────────────────────────────────────────────────────

  /** 0-based row offset, two-way bound to `<p-table [(first)]>`. Resets whenever {@link #query}
   *  changes — see there for why that is the right trigger and a filter change alone is not. */
  readonly first = linkedSignal<unknown, number>({
    source: this.#query,
    computation: () => 0,
  });

  /** Two-way bound to `<p-table [(rows)]>`. */
  readonly pageSize = signal(DEFAULT_PAGE_SIZE);

  readonly sortField = signal<string | undefined>(undefined);
  readonly sortOrder = signal(1);

  /** `"field asc"` / `"field desc"` — what the backend's `OrderBy` expects. */
  readonly #orderBy = computed(() => {
    const field = this.sortField();
    if (!field) return undefined;
    return `${field} ${this.sortOrder() === 1 ? 'asc' : 'desc'}`;
  });

  // ── the request, and what comes back ─────────────────────────────────────

  /**
   * Bumped by `reload()` / `refresh()` / `retry()`. A counter rather than `ResourceRef.reload()`
   * because that returns false and does nothing while the resource is idle or loading — a refresh
   * fired right after a save, with the first fetch still in flight, would be dropped. A params
   * change restarts the fetch in any state.
   */
  readonly #reloadTrigger = signal(0);

  /**
   * The request to send, or `undefined` for "don't". Deep equality means two triggers that produce
   * the same request — a signal and a debounced filter landing on the same values — fetch once.
   */
  readonly #request = computed(
    () => {
      const source = this.#source();
      if (!source) return undefined; // not connected yet → idle

      const params = source.params(this.#criteria() as Criteria<Record<string, unknown>>, {
        PageNumber: Math.floor(this.first() / this.pageSize()) + 1,
        PageSize: this.pageSize(),
        OrderBy: this.#orderBy(),
      });
      if (params === undefined) return undefined; // caller says "nothing to fetch" → idle

      // `fetch` rides along so `stream` needs no second lookup. `JSON.stringify` ignores
      // functions, so it plays no part in the equality check above.
      return { reload: this.#reloadTrigger(), params, fetch: source.fetch };
    },
    { equal: sameRequest },
  );

  readonly #resource = rxResource({
    params: () => this.#request(),
    stream: ({ params }) => params.fetch(params.params),
  });

  /**
   * The last loaded page, held through the next load so the rows and the record count stay on
   * screen for the length of the request instead of blanking and snapping back to a new number.
   *
   * Every refetch here is a params change — filters, paging, sort and `#reloadTrigger` alike — so
   * the resource drops its value for each one; see {@link heldValue}. This state never calls
   * `ResourceRef.reload()`, the one path that would keep it.
   */
  readonly #page = heldValue(this.#resource);

  /**
   * The last loaded page, whole — for a response that carries more than the rows and the count (the
   * ikas list's `searchScanLimit`), so the screen reads it here instead of copying it out of `fetch`.
   * Held through the next load like the rows it came with, and gone on a failure.
   */
  readonly page = this.#page;

  /**
   * Ticks on every `reload()`, `refresh()` and `retry()`. For whatever beside the table asks the same
   * question — counts per period — and must ask again whenever the table is asked again, whichever
   * of the three did it. Read it in that resource's `params`.
   */
  readonly reloads = this.#reloadTrigger.asReadonly();

  /** Rows of the last loaded page. Stays put while the next one loads — see {@link #page}. */
  readonly items = computed<TDto[]>(() => this.#page()?.items ?? []);
  readonly totalCount = computed(() => this.#page()?.totalCount ?? 0);
  /** Backend says there is another page. Drives the scroll sentinel. */
  readonly hasMore = computed(() => this.#page()?.hasNextPage ?? false);

  /**
   * The failed load's error, for a screen whose error state depends on *which* failure it was — a
   * connection that must be remade reads differently from a service that is down. `undefined` unless
   * `status()` is `'error'`.
   */
  readonly error = this.#resource.error;

  readonly status = computed<'idle' | 'loading' | 'success' | 'error'>(() => {
    if (this.#resource.error()) return 'error';
    if (this.#resource.isLoading()) return 'loading';
    return this.#page() ? 'success' : 'idle';
  });

  /**
   * A page has loaded and is still held, including during reloads. `status()` cannot tell
   * "loaded, maybe empty" from "never loaded" — both report `'loading'`.
   */
  readonly hasValue = computed(() => this.#page() !== undefined);

  /**
   * Items collected across `loadMore()` calls, for infinite-scroll grids. Derived from the
   * response, so it cannot desync: page one restarts the list, later pages append. A grid that
   * renders this must say so with {@link withInfiniteScroll} — that is what tells {@link refresh}
   * to restart rather than re-fetch a single page.
   */
  readonly accumulatedItems = linkedSignal<Page<TDto> | undefined, TDto[]>({
    source: this.#page,
    computation: (page, previous) => {
      if (!page) return previous?.value ?? [];
      if (page.pageNumber <= 1) return page.items;

      // Keyed on id, so a page that arrives twice (retry, refresh) cannot duplicate rows.
      const previousItems = previous?.value ?? [];
      const seen = new Set(previousItems.map((item) => this.#idSelector(item)));
      const fresh = page.items.filter((item) => !seen.has(this.#idSelector(item)));
      return fresh.length ? [...previousItems, ...fresh] : previousItems;
    },
  }).asReadonly();

  /**
   * The rows this screen is actually showing: {@link accumulatedItems} where it scrolls,
   * {@link items} where it pages.
   *
   * <p>Derived from {@link withInfiniteScroll}'s own predicate, which the state already holds — so
   * "the phone scrolls, the desk pages" is answered once, here, rather than re-decided by every
   * screen that renders a list. Three of them wrote the ternary out and could have disagreed with
   * their own `refresh()` about which mode they were in.</p>
   */
  readonly visibleItems = computed<TDto[]>(() =>
    this.#infiniteScroll()() ? this.accumulatedItems() : this.items(),
  );

  /**
   * Loaded, and holding nothing — as opposed to not loaded yet.
   *
   * <p>Reads {@link visibleItems}, so it means "the list this screen shows is empty" on either
   * mode. An empty-state card gated on the wrong one of the two flashes between pages.</p>
   */
  readonly isEmpty = computed(
    () => this.status() !== 'loading' && this.visibleItems().length === 0,
  );

  /**
   * A `loadMore()` failed, as opposed to an initial load — rows are already on screen. Grids show
   * an inline retry instead of "end of list", since `hasMore()` reads false on error.
   *
   * <p>Only where the list scrolls ({@link withInfiniteScroll}). A paginated table's later page is the
   * whole view — its rows are gone with the failure — so that failure is the list's, for the screen's
   * own error state; read as this, it left the table showing "no records" with no error and no retry.</p>
   */
  readonly loadMoreError = computed(
    () => this.status() === 'error' && this.first() > 0 && this.#infiniteScroll()(),
  );

  /**
   * A load failed and took the view with it — the first page, or any page of a paginated table — for the
   * screen's own error state with its retry. The other failure, {@link loadMoreError}, keeps the rows above
   * it and offers its retry in the footer.
   */
  readonly viewFailed = computed(() => this.status() === 'error' && !this.loadMoreError());

  // ── setup ────────────────────────────────────────────────────────────────

  /**
   * Wire the table to its data source. Safe from a field initializer, the constructor or
   * `ngOnInit` — the source is a signal, so it cannot race the resource's first run.
   *
   * **Call once per instance.** `debounced()` hands back a `Resource`, not a `ResourceRef`, so there
   * is no handle to dispose the previous one: a second call would leave the old debounce chain
   * subscribed to the old criteria signal for the component's lifetime. Nothing needs to re-connect
   * today — a source that has to change should read a signal inside `params`, which is reactive.
   */
  connectSource<TParams, TCriteria extends object>(
    source: TableSource<TDto, TParams, TCriteria, TPage>,
  ) {
    if (source.criteria) {
      // An explicit injector: `connectSource` is often called from `ngOnInit`, which is not an
      // injection context.
      this.#debouncedCriteria.set(
        debounced(
          source.criteria as Signal<Record<string, unknown>>,
          () => this.#waitOut(source.debounceMs ?? DEFAULT_DEBOUNCE_MS),
          { injector: this.#injector, equal: sameRequest },
        ),
      );
    }

    this.#source.set(source as unknown as ErasedSource<TDto, TPage>);
    return this;
  }

  /**
   * Listen to the filter boxes inside `host`: a change that follows a keystroke typed there waits out
   * the debounce, and any other — a pick from a list, a date from the calendar, a switch — is asked at
   * once. The filter panel calls this for its screen, with its own `DestroyRef`: the listeners go with
   * the element they are on, not with the state, which may outlive it. Without a call every change
   * waits, as it always did for a source whose filters nobody listens to.
   */
  watchTyping(host: HTMLElement, destroyRef: DestroyRef): void {
    this.#hearsTyping = true;
    // Only editing text is an `InputEvent`; a checkbox or a switch reports its toggle as a plain `Event`.
    const onInput = (event: Event) => {
      if (event instanceof InputEvent) this.#typedAt = Date.now();
    };
    // A number box (PrimeNG's InputNumber) cancels the keypress and writes the value itself, so no
    // `input` event follows its keystrokes: the key that edits a text box is heard on its way down instead.
    // A text box only — Space on a checkbox is a toggle, a pick.
    const onKeydown = (event: KeyboardEvent) => {
      const edits = event.key.length === 1 || event.key === 'Backspace' || event.key === 'Delete';
      if (edits && event.target instanceof HTMLInputElement && event.target.type === 'text') {
        this.#typedAt = Date.now();
      }
    };
    host.addEventListener('input', onInput);
    host.addEventListener('keydown', onKeydown);
    destroyRef.onDestroy(() => {
      host.removeEventListener('input', onInput);
      host.removeEventListener('keydown', onKeydown);
    });
  }

  /** What `debounced()` asks on every change: a promise to wait out, or nothing to apply it now. */
  #waitOut(ms: number): Promise<void> | void {
    const typed = Date.now() - this.#typedAt < ms;
    // One keystroke explains one change; the next pick must not inherit it.
    this.#typedAt = Number.NEGATIVE_INFINITY;
    if (this.#hearsTyping && !typed) return;
    return new Promise((resolve) => setTimeout(resolve, ms));
  }

  /** Rows per page. Also callable at runtime, e.g. when a grid/table toggle changes it. */
  withPageSize(size: number) {
    this.pageSize.set(size);
    return this;
  }

  /** Opt in to selection that survives paging and reloads. */
  withSelection(idSelector: (item: TDto) => string | number = this.#idSelector) {
    this.#idSelector = idSelector;
    return this;
  }

  /**
   * Declare that the consumer renders {@link accumulatedItems} — an infinite-scroll grid rather than
   * a paginated table. {@link refresh} is the command that needs to know; everything else behaves
   * the same either way.
   *
   * A predicate rather than a boolean, because one screen can be both: product-list drives a single
   * state from a table/grid toggle, so the answer changes while the state lives.
   */
  withInfiniteScroll(accumulating: () => boolean = () => true) {
    this.#infiniteScroll.set(accumulating);
    return this;
  }

  /** Called by `TableStateDirective` so `reset()` can clear PrimeNG's own sort and paging. */
  attachTable(table: Table): void {
    this.#tableRef = table;
  }

  // ── commands ─────────────────────────────────────────────────────────────

  /** Refetch from page one, keeping filters and sort. Use after a create or delete. */
  reload(): void {
    this.first.set(0);
    this.#reloadTrigger.update((tick) => tick + 1);
  }

  /**
   * What a "refresh" button means: show me the current data for what I am looking at. The two
   * rendering modes need opposite things from that, which is why the mode has to be declared —
   * see {@link withInfiniteScroll}.
   *
   * A paginated table re-fetches the page it is on: those rows *are* the view, and throwing the
   * user back to page one to see them refreshed helps nobody. An infinite-scroll grid restarts at
   * page one instead, because the view there is pages 1..N: one new row at the top shifts every
   * page down by one, so re-fetching page N alone returns rows whose ids {@link accumulatedItems}
   * has already collected, appends nothing, and leaves the click looking broken.
   */
  refresh(): void {
    if (this.#infiniteScroll()()) this.reload();
    else this.retry();
  }

  /**
   * Re-run the last request exactly as it stands — the page stays, and so does everything
   * {@link accumulatedItems} has collected. For retrying a `loadMore()` page that failed, and for
   * picking up an in-place edit the server owns.
   */
  retry(): void {
    this.#reloadTrigger.update((tick) => tick + 1);
  }

  /**
   * Back to defaults: filters, sort and page. PrimeNG's own `reset()` clears its sort arrow and
   * writes `first` back here through the two-way binding.
   *
   * No reload trigger. Everything this touches is already part of the request, so the refetch
   * follows on its own — and when nothing was set, nothing changes and no request goes out.
   * Bumping the trigger here would instead fire one request with the filters still in place,
   * before the cleared form has made it through the debounce.
   */
  reset(): void {
    const source = this.#source();
    source?.clear?.();
    // Apply the cleared criteria now instead of waiting out the debounce. Otherwise the sort reset
    // below lands first and the filters follow a debounce later — one click, two requests. When
    // the debounce does resolve it produces the same values, and `equal` drops it.
    this.#criteria.set(stripEmpty(source?.criteria?.() ?? {}));
    this.sortField.set(undefined);
    this.sortOrder.set(1);
    this.first.set(0);
    this.#tableRef?.reset();
  }

  // ── PrimeNG glue ─────────────────────────────────────────────────────────

  /**
   * `<p-table (onSort)>` handler. Paging needs no handler — `first` and `rows` bind two-way.
   * Leave `[sortField]` unbound: binding it makes PrimeNG re-sort and emit this event twice.
   *
   * <p>A column of {@link TableSource.descendingFirst}, clicked for the first time, is turned round to
   * highest-first. PrimeNG has no per-column first order — its `defaultSortOrder` is the whole table's, read
   * as the click lands — so its own answer is corrected here, by setting the table's `sortOrder` to match.
   * That is all it takes: PrimeNG emits this event first and only then tells its sort icons and the
   * header's `aria-sort` (`tableService.onSort`), which read the table's `sortOrder` when told. Nothing is
   * emitted again, so the request goes out once, already turned. The next click on that column flips it
   * from there, as any other.</p>
   */
  onSort(event: SortEvent): void {
    const field = event.field ?? undefined;
    let order = event.order ?? 1;
    const firstClick = field !== undefined && field !== this.sortField();
    if (firstClick && order === 1 && this.#source()?.descendingFirst?.includes(field)) {
      order = -1;
      if (this.#tableRef) this.#tableRef.sortOrder = order;
    }
    this.sortField.set(field);
    this.sortOrder.set(order);
  }

  /** Next page for infinite-scroll grids. No-op while loading or at the end of the list. */
  loadMore(): void {
    if (this.status() === 'loading' || !this.hasMore()) return;
    this.first.update((first) => first + this.pageSize());
  }

  // ── selection ────────────────────────────────────────────────────────────

  /** Full DTOs keyed by id, so selection survives paging and reloads. */
  readonly #selected = signal<ReadonlyMap<string | number, TDto>>(new Map());

  /** Every selected DTO across all pages. Use this for bulk actions. */
  readonly selection = computed<TDto[]>(() => Array.from(this.#selected().values()));

  /**
   * Selected DTOs among the rows the screen shows ({@link visibleItems}: the page where it pages, everything
   * loaded so far where it scrolls), as the objects PrimeNG rendered — it matches by reference.
   */
  readonly pageSelection = computed<TDto[]>(() => {
    const selected = this.#selected();
    return this.visibleItems().filter((item) => selected.has(this.#idSelector(item)));
  });

  /** Selected ids — use `.size` for counts and badges. */
  readonly selectedIds = computed<ReadonlySet<string | number>>(
    () => new Set(this.#selected().keys()),
  );

  /**
   * `<p-table (selectionChange)>` handler. PrimeNG only reports the rows on screen, so this replaces
   * that slice ({@link visibleItems}) and leaves the rest alone. Where the list scrolls the slice is every
   * row loaded so far, not the last screenful: a row picked earlier can still be unpicked.
   */
  setSelection(items: TDto[]): void {
    const shown = new Set(this.visibleItems().map((item) => this.#idSelector(item)));
    const next = new Map(this.#selected());
    for (const id of shown) next.delete(id);
    for (const item of items) next.set(this.#idSelector(item), item);
    this.#selected.set(next);
  }

  /** Clear every selection. Call after a bulk action completes. */
  clearSelection(): void {
    this.#selected.set(new Map());
  }
}
