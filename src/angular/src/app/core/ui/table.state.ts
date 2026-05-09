import { computed, DestroyRef, inject, Injectable, signal } from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormGroup } from '@angular/forms';
import { PaginatedList } from '@core/models/common.model';
import { PaginatorState } from 'primeng/paginator';
import { Table, TableLazyLoadEvent } from 'primeng/table';
import { debounceTime, distinctUntilChanged, Observable, of, skip, startWith } from 'rxjs';
import { isFilterValueActive } from '@core/utils/form.utils';

/**
 * Extracts the raw value type directly from the FormGroup's behavior.
 * - Handles nested FormGroups/FormArrays automatically.
 * - Converts `null` -> `undefined` for API compatibility.
 */
type RawFormValue<T extends FormGroup> = ReturnType<T['getRawValue']>;

export type FormCriteria<T extends FormGroup> = {
  [K in keyof RawFormValue<T>]: Exclude<RawFormValue<T>[K], null> | undefined;
};

/**
 * Pagination arguments tuple for backend API calls.
 * Backend uses [AsParameters] QueryParamsBase - accepts individual parameters.
 */
export type PaginationArgs = readonly [
  pageNumber: number,
  pageSize: number,
  orderBy: string | undefined,
  searchTerm: string | undefined,
];

/**
 * Filter configuration options
 */
export interface FilterOptions {
  /** Debounce time in milliseconds (default: 500) */
  debounceMs?: number;
  /** Minimum search term length before triggering API call (default: 2) */
  minSearchLength?: number;
  /** Form field name for search term (default: 'searchTerm') */
  searchFieldName?: string;
  /**
   * Minimum character length for individual text criteria fields (not searchTerm).
   * Any non-empty string criterion shorter than this value suppresses the request and shows a warning.
   * Default: 2.
   */
  minCriteriaLength?: number;
}

/**
 * Recursively converts null → undefined (NSwag compatibility).
 */
function removeNulls<T>(obj: unknown): T {
  if (obj === null) return undefined as T;
  if (obj instanceof Date) return obj as T;
  if (typeof obj !== 'object' || obj === undefined) return obj as T;
  if (Array.isArray(obj)) return obj.map(removeNulls) as T;

  const result: Record<string, unknown> = {};
  for (const key in obj) {
    if (Object.hasOwn(obj, key)) {
      result[key] = removeNulls((obj as Record<string, unknown>)[key]);
    }
  }
  return result as T;
}

/**
 * Modern type-safe table state management for PrimeNG lazy tables.
 *
 * **Pattern**: Fluent API with automatic type inference via Proxy Object
 * **Best Practice**: Form → connectSource order for clean type flow
 * **No DI Issues**: Single instance, no context violations
 *
 * @example
 * export class ProductsComponent {
 *   readonly filterForm = this.fb.group({
 *     categoryId: [null as number | null],
 *     state: [null as ProductState | null],
 *   });
 *
 *   readonly table = inject(TableState<ProductDto>);
 *
 *   ngOnInit() {
 *     this.table
 *       .withFilter(this.filterForm)
 *       .connectSource((f, args) => {
 *         return this.api.getProducts(
 *           f.categoryId, f.state, ...args
 *         );
 *       });
 *   }
 * }
 */
@Injectable()
export class TableState<TDto> {
  private readonly destroyRef = inject(DestroyRef);

  readonly page = signal(1);
  readonly pageSize = signal(10);
  readonly first = signal(0);
  readonly sortField = signal<string | undefined>(undefined);
  readonly sortOrder = signal<number>(1);

  private filterForm?: FormGroup;
  private filterOptions: FilterOptions = {
    debounceMs: 500,
    minSearchLength: 2,
    searchFieldName: 'searchTerm',
    minCriteriaLength: 2,
  };

  /** True when any text criteria field is non-empty but shorter than minCriteriaLength. */
  readonly shortCriteriaWarning = signal(false);
  /** Configured minimum criteria length (default: 2). Reactive — safe to use in templates. */
  readonly minCriteriaLengthValue = signal(2);

  private apiFn?: (
    criteria: unknown,
    pagination: PaginationArgs,
  ) => Observable<PaginatedList<TDto>>;
  private tableRef?: Table;
  private readonly reloadTrigger = signal(0);
  private defaultSortField?: string;
  private defaultSortOrder = 1;

  // rxResource for reactive data loading - Angular v21 best practice
  private readonly dataResource = rxResource({
    params: () => ({
      trigger: this.reloadTrigger(),
      page: this.page(),
      pageSize: this.pageSize(),
      sortField: this.sortField(),
      sortOrder: this.sortOrder(),
      filterValues: this.filterForm?.getRawValue(),
    }),
    stream: ({ params }) => {
      if (!this.apiFn) {
        return of({ items: [] as TDto[], totalCount: 0 });
      }

      // Get all form values and separate searchTerm from filter criteria
      const searchFieldName = this.filterOptions.searchFieldName || 'searchTerm';
      const formValues = params.filterValues || {};
      const searchTerm = formValues[searchFieldName];
      const criteriaValues = { ...formValues };
      delete criteriaValues[searchFieldName];

      // Minimum search length validation (configurable)
      const minLength = this.filterOptions.minSearchLength ?? 2;
      if (searchTerm && searchTerm.length > 0 && searchTerm.length < minLength) {
        return of({ items: [] as TDto[], totalCount: 0 });
      }

      // Minimum criteria length: suppress request if any text filter value is too short
      const minCriteriaLength = this.filterOptions.minCriteriaLength ?? 2;
      const tooShort = Object.values(criteriaValues).some(
        (v) => typeof v === 'string' && v.length > 0 && v.length < minCriteriaLength,
      );
      if (tooShort) {
        return of({ items: [] as TDto[], totalCount: 0 });
      }

      // Prepare filter criteria (categoryId, state, storeId, etc.) - excludes searchTerm
      const criteria = removeNulls(criteriaValues);

      // Prepare pagination tuple for spread operator
      const sortDirection = params.sortOrder === 1 ? 'asc' : 'desc';
      const orderBy = params.sortField ? `${params.sortField} ${sortDirection}` : undefined;

      const pagination: PaginationArgs = [
        params.page,
        params.pageSize,
        orderBy,
        searchTerm || undefined,
      ];

      return this.apiFn(criteria, pagination);
    },
  });

  // Computed signals from rxResource - NO manual subscriptions needed!
  // hasValue() returns false when status is 'error' or value is undefined — safe to call .value() after.
  readonly items = computed(() =>
    this.dataResource.hasValue() ? (this.dataResource.value()?.items ?? []) : ([] as TDto[]),
  );
  readonly totalCount = computed(() =>
    this.dataResource.hasValue() ? (this.dataResource.value()?.totalCount ?? 0) : 0,
  );
  readonly status = computed<'idle' | 'loading' | 'success' | 'error'>(() => {
    if (this.dataResource.error()) return 'error';
    if (this.dataResource.isLoading()) return 'loading';
    return this.dataResource.value() ? 'success' : 'idle';
  });

  /**
   * Connect API source WITHOUT a filter form.
   * Useful for simple lists or dashboard tables.
   *
   * @example
   * this.table.connectSource((args) => {
   *   return this.api.getRecentProducts(...args);
   * });
   */
  connectSource(factoryFn: (pagination: PaginationArgs) => Observable<PaginatedList<TDto>>): this {
    this.apiFn = (_, pagination) => factoryFn(pagination);
    return this;
  }

  /**
   * Fluent API: Attach filter form and chain to connectSource.
   *
   * @example
   * this.table
   *   .withFilter(this.filterForm, { minSearchLength: 3 })
   *   .connectSource((f, args) => {
   *     return this.api.getProducts(f.categoryId, ...args);
   *   });
   */
  withFilter<TForm extends FormGroup>(form: TForm, options?: FilterOptions) {
    this.filterForm = form;
    this.filterOptions = { ...this.filterOptions, ...options };
    this.minCriteriaLengthValue.set(this.filterOptions.minCriteriaLength ?? 2);
    this.setupFilterListener(this.filterOptions.debounceMs ?? 500);

    return {
      connectSource: (
        factoryFn: (
          criteria: FormCriteria<TForm>,
          pagination: PaginationArgs,
        ) => Observable<PaginatedList<TDto>>,
      ): TableState<TDto> => {
        this.apiFn = (criteria, pagination) =>
          factoryFn(criteria as FormCriteria<TForm>, pagination);
        return this;
      },
    };
  }

  /**
   * Set initial page size.
   */
  withPageSize(size: number): this {
    this.pageSize.set(size);
    return this;
  }

  /**
   * Set default sort field and order before the table renders.
   * Prevents a double-request on initialization caused by PrimeNG firing an
   * unsorted lazyLoad event first and then a sorted one when the static
   * sortField attribute is applied.
   * Bind [sortField]="table.sortField()" and [sortOrder]="table.sortOrder()"
   * on the p-table so PrimeNG starts with the same state.
   *
   * @example
   * this.table
   *   .withFilter(this.filterForm)
   *   .connectSource(...)
   *   .withDefaultSort('code');
   */
  withDefaultSort(sortField: string, sortOrder = 1): this {
    this.defaultSortField = sortField;
    this.defaultSortOrder = sortOrder;
    this.sortField.set(sortField);
    this.sortOrder.set(sortOrder);
    return this;
  }

  /**
   * Bind PrimeNG Table reference for full reset capability.
   */
  withTableRef(tableRef: Table): this {
    this.tableRef = tableRef;
    return this;
  }

  /**
   * Reload table with current filters and pagination.
   */
  reload(): void {
    this.reloadTrigger.update((v) => v + 1);
  }

  private formIsEmpty(): boolean {
    if (!this.filterForm) return true;
    return Object.values(this.filterForm.value as Record<string, unknown>).every(
      (val) => !isFilterValueActive(val),
    );
  }

  /**
   * Reset to initial state, restoring any configured default sort.
   * No-ops when form values, page, and sort are already at defaults.
   */
  reset(): void {
    const alreadyDefault =
      this.formIsEmpty() &&
      this.page() === 1 &&
      this.sortField() === this.defaultSortField &&
      this.sortOrder() === this.defaultSortOrder;

    if (alreadyDefault) return;

    this.page.set(1);
    this.first.set(0);
    this.sortField.set(this.defaultSortField);
    this.sortOrder.set(this.defaultSortOrder);
    this.shortCriteriaWarning.set(false);
    this.filterForm?.reset();
    this.tableRef?.reset();
    this.reload();
  }

  /**
   * Handle standalone p-paginator events (grid/card views without p-table).
   * Wire to (onPageChange) on p-paginator.
   */
  onPageChange(event: PaginatorState): void {
    const first = event.first ?? 0;
    const rows = event.rows ?? this.pageSize();
    this.page.set(Math.floor(first / rows) + 1);
    this.first.set(first);
    if (rows !== this.pageSize()) {
      this.pageSize.set(rows);
    }
  }

  /**
   * Handle PrimeNG lazy load events.
   */
  onLazyLoad(event: TableLazyLoadEvent): void {
    const pageNumber = Math.floor((event.first ?? 0) / (event.rows ?? 10)) + 1;
    this.page.set(pageNumber);
    this.first.set(event.first ?? 0);

    if (event.rows) {
      this.pageSize.set(event.rows);
    }

    if (event.sortField) {
      this.sortField.set(event.sortField as string);
      this.sortOrder.set(event.sortOrder ?? 1);
    } else {
      this.sortField.set(undefined);
    }
  }

  private setupFilterListener(debounce: number): void {
    if (!this.filterForm) return;

    this.filterForm.valueChanges
      .pipe(
        startWith(this.filterForm.value),
        skip(1), // always drops the startWith sentinel synchronously before debounce
        debounceTime(debounce),
        distinctUntilChanged((prev, curr) => JSON.stringify(prev) === JSON.stringify(curr)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((formValues) => {
        // Skip the debounced reload triggered by a programmatic reset() call;
        // reset() already calls reload() immediately and marks the form pristine.
        if (this.filterForm?.pristine) return;

        const searchFieldName = this.filterOptions.searchFieldName ?? 'searchTerm';
        const minCriteriaLength = this.filterOptions.minCriteriaLength ?? 2;
        const criteriaValues = { ...formValues };
        delete criteriaValues[searchFieldName];

        const tooShort = Object.values(criteriaValues).some(
          (v) => typeof v === 'string' && v.length > 0 && v.length < minCriteriaLength,
        );
        this.shortCriteriaWarning.set(tooShort);
        if (tooShort) return;

        this.page.set(1);
        this.first.set(0);
        this.reload();
      });
  }
}
