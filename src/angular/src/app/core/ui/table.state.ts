import { DestroyRef, effect, inject, Injectable, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormGroup } from '@angular/forms';
import { Table, TableLazyLoadEvent } from 'primeng/table';
import { Observable } from 'rxjs';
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
  readonly items = signal<TDto[]>([]);
  readonly totalCount = signal(0);
  readonly status = signal<'idle' | 'loading' | 'success' | 'error'>('idle');

  private filterForm?: FormGroup;
  private apiFn?: (
    criteria: unknown,
    standardArgs: StandardPaginationArgs
  ) => Observable<PaginatedList<TDto>>;
  private tableRef?: Table;
  private readonly reloadTrigger = signal(0);

  constructor() {
    effect(() => {
      this.reloadTrigger();
      this.page();
      this.pageSize();
      this.sortField();
      this.sortOrder();

      untracked(() => {
        if (this.apiFn) {
          this.load();
        }
      });
    });
  }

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

  private load(): void {
    if (!this.apiFn) return;

    // Get all form values and separate searchTerm from filter criteria
    const rawValues = this.filterForm?.getRawValue() || {};
    const { searchTerm, ...criteriaValues } = rawValues;

    // Minimum search length validation (prevent API calls for 1-char searches)
    if (searchTerm && searchTerm.length > 0 && searchTerm.length < 2) {
      this.status.set('idle');
      return;
    }

    // Prepare filter criteria (categoryId, state, storeId, etc.) - excludes searchTerm
    const criteria = removeNulls(criteriaValues);

    // Prepare standard pagination args (page, size, orderBy, searchTerm)
    // searchTerm goes here (QueryParamsBase), NOT in criteria
    const sortDirection = this.sortOrder() === 1 ? 'asc' : 'desc';
    const orderBy = this.sortField() ? `${this.sortField()} ${sortDirection}` : undefined;

    const standardArgs: StandardPaginationArgs = [
      this.page(),
      this.pageSize(),
      orderBy,
      searchTerm || undefined, // undefined prevents empty query string param
    ];

    this.status.set('loading');

    this.apiFn(criteria, standardArgs)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => {
          this.items.set(result.items);
          this.totalCount.set(result.totalCount);
          this.status.set('success');
        },
        error: (error) => {
          console.error('TableState load error:', error);
          this.status.set('error');
          this.items.set([]);
          this.totalCount.set(0);
        },
      });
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
