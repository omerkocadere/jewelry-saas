import {
  computed,
  DestroyRef,
  inject,
  Injectable,
  linkedSignal,
  Signal,
  signal,
} from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormGroup } from '@angular/forms';
import { PaginatedList } from '@core/models/common.model';
import { isFilterValueActive } from '@core/utils/form.utils';
import { PaginatorState } from 'primeng/paginator';
import { Table, TableLazyLoadEvent } from 'primeng/table';
import { debounceTime, distinctUntilChanged, Observable, of } from 'rxjs';

/**
 * Strips `null` from a FormGroup's raw value type — backend criteria are typed
 * with optional fields, not nullable ones, so NSwag-generated clients accept `T | undefined`.
 */
type RawFormValue<T extends FormGroup> = ReturnType<T['getRawValue']>;
export type FormCriteria<T extends FormGroup> = {
  [K in keyof RawFormValue<T>]: Exclude<RawFormValue<T>[K], null> | undefined;
};

/**
 * Pagination tuple spread as the trailing arguments of every paginated NSwag method
 * (`QueryParamsBase` on the backend: `[page, pageSize, orderBy, searchTerm]`).
 */
export type PaginationArgs = readonly [
  pageNumber: number,
  pageSize: number,
  orderBy: string | undefined,
  searchTerm: string | undefined,
];

export interface FilterOptions {
  /** Debounce on form value changes. Default 500ms. */
  debounceMs?: number;
  /** Form field name treated as the free-text search param. Default `'searchTerm'`. */
  searchFieldName?: string;
  /**
   * Minimum text length before a request fires. When any string field is non-empty
   * but shorter than this, the request is suppressed and `shortCriteriaWarning`
   * flips on. Set to 0 to disable.
   */
  minLength?: number;
}

const DEFAULTS: Required<FilterOptions> = {
  debounceMs: 500,
  searchFieldName: 'searchTerm',
  minLength: 0,
};

/** Treat `null`, `undefined`, and `''` as the same "empty" so a typed-then-cleared field doesn't refetch. */
function normalizeForCompare(v: unknown): unknown {
  if (v === '' || v === null) return undefined;
  if (Array.isArray(v)) return v.map(normalizeForCompare);
  if (v && typeof v === 'object' && !(v instanceof Date)) {
    return Object.fromEntries(Object.entries(v).map(([k, val]) => [k, normalizeForCompare(val)]));
  }
  return v;
}

/** Deep equality with `null` / `''` normalization. */
const deepEqual = (a: unknown, b: unknown) =>
  JSON.stringify(normalizeForCompare(a)) === JSON.stringify(normalizeForCompare(b));

/** Recursively converts `null` → `undefined` so criteria match NSwag's optional types. */
function removeNulls<T>(obj: unknown): T {
  if (obj === null) return undefined as T;
  if (obj instanceof Date) return obj as T;
  // `null` is handled above; `undefined` and primitives fall through here because
  // `typeof undefined === 'undefined'` — it can never satisfy `typeof obj === 'object'`.
  if (typeof obj !== 'object') return obj as T;
  if (Array.isArray(obj)) return obj.map(removeNulls) as T;
  const out: Record<string, unknown> = {};
  for (const k in obj) {
    if (Object.hasOwn(obj, k)) out[k] = removeNulls((obj as Record<string, unknown>)[k]);
  }
  return out as T;
}

/**
 * Lazy table state for PrimeNG: pagination, sorting, debounced filtering, caching.
 *
 * **Reactivity model:** every state signal feeds into one `rxResource`. A single
 * `.set()` on any of them triggers exactly one API call — no manual `reload()`
 * orchestration is needed. Angular batches concurrent signal writes.
 *
 * @example
 * readonly table = inject(TableState<ProductDto>);
 *
 * ngOnInit() {
 *   this.table
 *     .withFilter(this.filterForm, { minLength: 2 })
 *     .connectSource((f, args) => this.api.getProducts(f.categoryId, ...args));
 * }
 */
@Injectable()
export class TableState<TDto> {
  private readonly destroyRef = inject(DestroyRef);

  readonly page = signal(1);
  readonly pageSize = signal(10);
  readonly first = signal(0);
  readonly sortField = signal<string | undefined>(undefined);
  readonly sortOrder = signal(1);

  /** Set by `withFilter()`. Public so `FilterPanel` can subscribe via DI. */
  filterForm?: FormGroup;

  /** Exposed for `FilterPanel` so it can apply the same `minLength` to the badge count. */
  readonly minLengthValue = signal(DEFAULTS.minLength);

  /** True when any text field is non-empty but shorter than `minLength`. */
  readonly shortCriteriaWarning = signal(false);

  /** Number of filters applied to the API. Drives `FilterPanel`'s badge. */
  readonly activeFilterCount = signal(0);

  private opts = DEFAULTS;
  private tableRef?: Table;
  private defaultSortField?: string;
  private defaultSortOrder = 1;
  private apiFn?: (criteria: unknown, p: PaginationArgs) => Observable<PaginatedList<TDto>>;

  // ── DTO-based selection (opt-in via withSelection()) ─────────────────
  // Stores full DTO objects keyed by their ID so selection survives page
  // changes and business logic (hasMixedStores, etc.) sees all selected
  // items regardless of which page is currently loaded.
  private _idSelector: (item: TDto) => string | number = (item) =>
    (item as Record<string, unknown>)['id'] as string | number;
  private readonly _selectedDtos = signal<ReadonlyMap<string | number, TDto>>(new Map());

  /**
   * Drives `rxResource`. Deep equality is essential: `reset()` uses `emitEvent: true`
   * so the badge updates immediately, then the debounce fires the same empty values
   * 500ms later — deep equality short-circuits that into a no-op.
   */
  private readonly apiValues = signal<Record<string, unknown>>({}, { equal: deepEqual });

  /**
   * Optional external signal filter set by `withSignalFilter()`.
   * When present, `params()` reads it directly — Angular tracks it without any effect().
   */
  private externalFilter: Signal<Record<string, unknown>> | null = null;

  /** Incremented by `reload()` to force a refetch without changing form/pagination state. */
  private readonly reloadTrigger = signal(0);

  private readonly resource = rxResource({
    params: () => ({
      trigger: this.reloadTrigger(),
      page: this.page(),
      pageSize: this.pageSize(),
      sortField: this.sortField(),
      sortOrder: this.sortOrder(),
      values: this.externalFilter ? this.externalFilter() : this.apiValues(),
    }),
    stream: ({ params }) => {
      if (!this.apiFn) {
        const empty: PaginatedList<TDto> = {
          items: [],
          totalCount: 0,
          pageNumber: 1,
          totalPages: 0,
          hasPreviousPage: false,
          hasNextPage: false,
        };
        return of(empty);
      }

      const searchTerm = params.values[this.opts.searchFieldName] as string | undefined;
      const criteria = Object.fromEntries(
        Object.entries(params.values).filter(([k]) => k !== this.opts.searchFieldName),
      );
      const direction = params.sortOrder === 1 ? 'asc' : 'desc';
      const orderBy = params.sortField ? `${params.sortField} ${direction}` : undefined;

      return this.apiFn(removeNulls(criteria), [
        params.page,
        params.pageSize,
        orderBy,
        searchTerm || undefined,
      ]);
    },
  });

  // `hasValue()` guards against the brief error/undefined window so consumers never see `null`.
  readonly items = computed(() =>
    this.resource.hasValue() ? (this.resource.value()?.items ?? []) : ([] as TDto[]),
  );
  readonly totalCount = computed(() =>
    this.resource.hasValue() ? (this.resource.value()?.totalCount ?? 0) : 0,
  );
  readonly status = computed<'idle' | 'loading' | 'success' | 'error'>(() => {
    if (this.resource.error()) return 'error';
    if (this.resource.isLoading()) return 'loading';
    return this.resource.value() ? 'success' : 'idle';
  });
  /**
   * True once at least one page has loaded and its value is still held — including during reloads,
   * since the resource retains its previous value while `status()` is momentarily `'loading'`.
   * Distinguishes "loaded (even to an empty result)" from "never loaded", which `status()` alone
   * cannot: both the first load and a reload report `'loading'`. Consumers that want to show
   * result metadata (e.g. a total-count label) without flickering on every table interaction should
   * gate on this rather than on `status() === 'success'`.
   */
  readonly hasValue = computed(() => this.resource.hasValue());

  /**
   * Accumulated items across sequential `loadMore()` calls — for infinite-scroll grids.
   * Derived purely from the resource value (which carries `pageNumber`/`hasNextPage`), so there is
   * no desync with the `page` signal. `linkedSignal` resets the accumulation whenever a fresh
   * page 1 arrives (filter/sort/reload all reset to page 1) and appends on each subsequent page.
   * Lazy like `computed`: table/paginator consumers that never read it pay nothing.
   */
  private readonly _accumulated = linkedSignal<PaginatedList<TDto> | null, TDto[]>({
    source: () => (this.resource.hasValue() ? this.resource.value() : null),
    computation: (data, prev) => {
      if (!data) return prev?.value ?? [];
      if (data.pageNumber <= 1) return data.items ?? []; // fresh start (filter/sort/reload)

      // Append only rows we haven't accumulated yet. Keying on id (not on the
      // previous source's pageNumber) makes this idempotent: a page that re-arrives
      // — e.g. via refresh()/retry, where the previous source briefly goes null
      // during loading — can no longer duplicate rows.
      const prevItems = prev?.value ?? [];
      const seen = new Set(prevItems.map((it) => this._idSelector(it)));
      const fresh = (data.items ?? []).filter((it) => !seen.has(this._idSelector(it)));
      return fresh.length ? [...prevItems, ...fresh] : prevItems;
    },
  });

  /** Read-only accumulated list for infinite-scroll grids. Only meaningful with sequential `loadMore()`. */
  readonly accumulatedItems = this._accumulated.asReadonly();

  /**
   * Whether the backend reports a further page (drives the scroll sentinel).
   * Guarded with `hasValue()`: reading `resource.value()` in the error state throws at
   * runtime (Angular resource contract), and the grid template reads `hasMore()` during
   * render — so an unguarded read would crash change detection on a failed fetch.
   */
  readonly hasMore = computed(() =>
    this.resource.hasValue() ? (this.resource.value()?.hasNextPage ?? false) : false,
  );

  /**
   * True when an infinite-scroll `loadMore()` (page > 1) failed — as opposed to an initial or
   * `reload()` failure (page 1), which lands the whole grid in an error state. The errored page
   * number disambiguates the two: `loadMore()` advances `page` *before* the fetch, so a failure
   * with `page > 1` is always a load-more failure with rows already on screen.
   *
   * Grids bind this to show an inline "couldn't load more — retry" affordance instead of falsely
   * reporting end-of-list (`hasMore()` reads `null` and returns false in the error state). Retry
   * with `refresh()`, which re-fetches the same failed page and appends it.
   */
  readonly loadMoreError = computed(() => this.status() === 'error' && this.page() > 1);

  /** Wire a source without a filter form — simple lists, dashboard tables. */
  connectSource(fn: (p: PaginationArgs) => Observable<PaginatedList<TDto>>): this {
    this.apiFn = (_, p) => fn(p);
    return this;
  }
  /**
   * Attach a signal as the filter source — Angular tracks the signal directly inside
   * `params()`, so no FormGroup, no effect(), no patchValue() needed.
   *
   * Ideal when the filter is a computed signal (e.g. `resolvedTenantId`) rather than a form.
   *
   * ```ts
   * this.ledgerTable
   *   .withSignalFilter(this.store.resolvedTenantId)
   *   .connectSource((f, args) =>
   *     f['tenantId'] == null ? EMPTY : this.client.getLedger(f['tenantId'] as number, ...args)
   *   );
   * ```
   */
  withSignalFilter<T extends Record<string, unknown>>(source: Signal<T>) {
    this.externalFilter = source;
    return {
      connectSource: (
        fn: (criteria: T, p: PaginationArgs) => Observable<PaginatedList<TDto>>,
      ): TableState<TDto> => {
        this.apiFn = (c, p) => fn(c as T, p);
        return this;
      },
    };
  }

  /**
   * Attach a filter form and chain `.connectSource()`. On each debounced change:
   * if any string field is shorter than `minLength`, the request is suppressed and
   * the existing list stays intact — `apiValues` is only written with applied values.
   */
  withFilter<TForm extends FormGroup>(form: TForm, options?: FilterOptions) {
    this.filterForm = form;
    this.opts = { ...DEFAULTS, ...options };
    this.minLengthValue.set(this.opts.minLength);
    this.apiValues.set(form.getRawValue());

    form.valueChanges
      .pipe(
        debounceTime(this.opts.debounceMs),
        distinctUntilChanged(deepEqual),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe(() => {
        const values = form.getRawValue();
        this.activeFilterCount.set(this.countActive(values));

        if (this.opts.minLength > 0) {
          const tooShort = Object.values(values).some(
            (v) => typeof v === 'string' && v.length > 0 && v.length < this.opts.minLength,
          );
          this.shortCriteriaWarning.set(tooShort);
          if (tooShort) return; // apiValues untouched → list stays, no request fires
        }

        this.page.set(1);
        this.first.set(0);
        this.apiValues.set(values);
      });

    return {
      connectSource: (
        fn: (criteria: FormCriteria<TForm>, p: PaginationArgs) => Observable<PaginatedList<TDto>>,
      ): TableState<TDto> => {
        this.apiFn = (c, p) => fn(c as FormCriteria<TForm>, p);
        return this;
      },
    };
  }

  withPageSize(size: number): this {
    this.pageSize.set(size);
    return this;
  }

  /**
   * Set the default sort before the first render. Without this, PrimeNG emits an
   * unsorted lazyLoad first, then a sorted one when the template's static `sortField`
   * applies — two requests instead of one. Bind `[sortField]` / `[sortOrder]` on
   * `<p-table>` so PrimeNG and TableState start in lockstep.
   */
  withDefaultSort(field: string, order = 1): this {
    this.defaultSortField = field;
    this.defaultSortOrder = order;
    this.sortField.set(field);
    this.sortOrder.set(order);
    return this;
  }

  /** Bind the underlying PrimeNG table so `reset()` can clear its internal pagination state. */
  withTableRef(ref: Table): this {
    this.tableRef = ref;
    return this;
  }

  /** Refetch with current filters and pagination, jumping back to page 1. */
  reload(): void {
    this.page.set(1);
    this.first.set(0);
    this.reloadTrigger.update((v) => v + 1);
  }

  /** Refetch keeping the current page, sort, and filters (unlike reload() which jumps to page 1). */
  refresh(): void {
    this.reloadTrigger.update((v) => v + 1);
  }

  /**
   * Restore filter form, pagination, and sort to their defaults. No-op when
   * already at defaults — keeps the FilterPanel "clear" button cheap to spam.
   */
  reset(): void {
    if (this.isAtDefaults()) return;

    this.page.set(1);
    this.first.set(0);
    this.sortField.set(this.defaultSortField);
    this.sortOrder.set(this.defaultSortOrder);
    this.tableRef?.reset();

    if (this.filterForm) {
      this.shortCriteriaWarning.set(false);
      this.activeFilterCount.set(0);
      this.filterForm.reset();
      this.apiValues.set(this.filterForm.getRawValue());
    } else {
      this.reloadTrigger.update((v) => v + 1);
    }
  }

  private countActive(values: Record<string, unknown>): number {
    const min = Math.max(this.opts.minLength, 1);
    return Object.values(values).filter(
      (v) => isFilterValueActive(v) && (typeof v !== 'string' || v.length >= min),
    ).length;
  }

  /** Standalone `<p-paginator>` handler — for grid/card views without `<p-table>`. */
  onPageChange(e: PaginatorState): void {
    const first = e.first ?? 0;
    const rows = e.rows ?? this.pageSize();
    this.page.set(Math.floor(first / rows) + 1);
    this.first.set(first);
    if (rows !== this.pageSize()) this.pageSize.set(rows);
  }

  /** `<p-table (onLazyLoad)>` handler — pagination + sort in one event. */
  onLazyLoad(e: TableLazyLoadEvent): void {
    this.page.set(Math.floor((e.first ?? 0) / (e.rows ?? 10)) + 1);
    this.first.set(e.first ?? 0);
    if (e.rows) this.pageSize.set(e.rows);
    if (e.sortField) {
      this.sortField.set(e.sortField as string);
      this.sortOrder.set(e.sortOrder ?? 1);
    } else {
      this.sortField.set(undefined);
    }
  }

  /**
   * Advance one page for infinite-scroll grids. No-op while loading or when there is no next page,
   * so the scroll sentinel can fire freely without guards on its side.
   */
  loadMore(): void {
    if (this.status() === 'loading' || !this.hasMore()) return;
    const next = this.page() + 1;
    this.page.set(next);
    this.first.set((next - 1) * this.pageSize());
  }

  private isAtDefaults(): boolean {
    return (
      this.formIsEmpty() &&
      this.page() === 1 &&
      this.sortField() === this.defaultSortField &&
      this.sortOrder() === this.defaultSortOrder
    );
  }

  private formIsEmpty(): boolean {
    if (!this.filterForm) return true;
    return Object.values(this.filterForm.value as Record<string, unknown>).every(
      (v) => !isFilterValueActive(v),
    );
  }

  // ── ID-based selection API ────────────────────────────────────────

  /**
   * Opt-in: persist selection across page changes and filter reloads.
   * Chain anywhere in setup — no ordering requirement.
   */
  withSelection(
    idSelector: (item: TDto) => string | number = (item) =>
      (item as Record<string, unknown>)['id'] as string | number,
  ): this {
    this._idSelector = idSelector;
    return this;
  }

  /**
   * All selected DTOs across every page. Use this for business logic
   * (hasMixedStores, bulk delete, etc.). Only non-empty after `withSelection()`.
   */
  readonly selection = computed<TDto[]>(() => Array.from(this._selectedDtos().values()));

  /**
   * Selected DTOs on the current page only, using the same object references
   * PrimeNG rendered. Bind to `[selection]` — PrimeNG checks rows by reference.
   */
  readonly pageSelection = computed<TDto[]>(() => {
    const map = this._selectedDtos();
    return this.items().filter((item) => map.has(this._idSelector(item)));
  });

  /**
   * Called from PrimeNG's `(selectionChange)`. Merges current-page changes
   * into the DTO map while preserving selections from other pages.
   *
   * PrimeNG limitation: `(selectionChange)` only fires with current-page items.
   * Navigating to page 2 would wipe page 1 selections. To prevent this, we
   * replace only the current page's slice while preserving other pages.
   */
  setSelection(items: TDto[]): void {
    const currentPageIds = new Set(this.items().map((i) => this._idSelector(i)));
    const next = new Map<string | number, TDto>(this._selectedDtos() as Map<string | number, TDto>);
    for (const id of currentPageIds) next.delete(id);
    for (const item of items) next.set(this._idSelector(item), item);
    this._selectedDtos.set(next);
  }

  /** Clear all selections. Call after a bulk action completes. */
  clearSelection(): void {
    this._selectedDtos.set(new Map());
  }

  /**
   * Reactive signal of selected IDs. Use `.size` for count checks in templates.
   * (`productsTable.selectedIds().size > 0`)
   */
  readonly selectedIds = computed<ReadonlySet<string | number>>(
    () => new Set(this._selectedDtos().keys()),
  );
}
