import { computed, DestroyRef, inject, Injectable, signal } from '@angular/core';
import { takeUntilDestroyed, rxResource } from '@angular/core/rxjs-interop';
import { FormGroup } from '@angular/forms';
import { Table, TableLazyLoadEvent } from 'primeng/table';
import { Observable, of } from 'rxjs';
import { debounceTime, distinctUntilChanged, skip, startWith } from 'rxjs/operators';
import { PaginatedList } from '../models';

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
 * Standard pagination arguments: [page, size, orderBy, search]
 */
export type StandardPaginationArgs = [
  pageNumber: number,
  pageSize: number,
  orderBy: string | undefined,
  searchTerm: string | undefined
];

/**
 * Recursively converts null → undefined (NSwag compatibility).
 */
function removeNulls<T>(obj: unknown): T {
  if (obj === null) return undefined as T;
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
 *         return this.api.getProducts(f.categoryId, f.state, ...args);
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
  private apiFn?: (
    criteria: unknown,
    standardArgs: StandardPaginationArgs
  ) => Observable<PaginatedList<TDto>>;
  private tableRef?: Table;
  private readonly reloadTrigger = signal(0);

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
      const { searchTerm, ...criteriaValues } = params.filterValues || {};

      // Minimum search length validation (prevent API calls for 1-char searches)
      if (searchTerm && searchTerm.length > 0 && searchTerm.length < 2) {
        return of({ items: [] as TDto[], totalCount: 0 });
      }

      // Prepare filter criteria (categoryId, state, storeId, etc.) - excludes searchTerm
      const criteria = removeNulls(criteriaValues);

      // Prepare standard pagination args (page, size, orderBy, searchTerm)
      const sortDirection = params.sortOrder === 1 ? 'asc' : 'desc';
      const orderBy = params.sortField ? `${params.sortField} ${sortDirection}` : undefined;

      const standardArgs: StandardPaginationArgs = [
        params.page,
        params.pageSize,
        orderBy,
        searchTerm || undefined,
      ];

      return this.apiFn(criteria, standardArgs);
    },
  });

  // Computed signals from rxResource - NO manual subscriptions needed!
  readonly items = computed(() => this.dataResource.value()?.items ?? []);
  readonly totalCount = computed(() => this.dataResource.value()?.totalCount ?? 0);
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
   * this.table.connectSource((args) => this.api.getRecentProducts(...args));
   */
  connectSource(
    factoryFn: (args: StandardPaginationArgs) => Observable<PaginatedList<TDto>>
  ): this {
    this.apiFn = (_, args) => factoryFn(args);
    return this;
  }

  /**
   * Fluent API: Attach filter form and chain to connectSource.
   *
   * @example
   * this.table
   *   .withFilter(this.filterForm)
   *   .connectSource((f, args) => this.api.getProducts(f.categoryId, ...args));
   */
  withFilter<TForm extends FormGroup>(form: TForm, debounceMs = 500) {
    this.filterForm = form;
    this.setupFilterListener(debounceMs);

    return {
      connectSource: (
        factoryFn: (
          criteria: FormCriteria<TForm>,
          args: StandardPaginationArgs
        ) => Observable<PaginatedList<TDto>>
      ): TableState<TDto> => {
        this.apiFn = (criteria, args) => factoryFn(criteria as FormCriteria<TForm>, args);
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

  /**
   * Reset to initial state.
   */
  reset(): void {
    this.page.set(1);
    this.first.set(0);
    this.sortField.set(undefined);
    this.filterForm?.reset();
    this.tableRef?.reset();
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
        debounceTime(debounce),
        distinctUntilChanged((prev, curr) => JSON.stringify(prev) === JSON.stringify(curr)),
        skip(1),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe(() => {
        this.page.set(1);
        this.first.set(0);
        this.reload();
      });
  }
}
