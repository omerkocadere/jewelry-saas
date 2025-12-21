import { DestroyRef, effect, inject, Injectable, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormGroup } from '@angular/forms';
import { Table, TableLazyLoadEvent } from 'primeng/table';
import { Observable } from 'rxjs';
import { debounceTime, distinctUntilChanged, skip, startWith } from 'rxjs/operators';
import { PaginatedList } from '../models';

/**
 * TableState - Reusable table state management service
 *
 * **Zero-Lambda Pattern**: Just pass method reference, automatic parameter mapping!
 * **PrimeNG Table Integration**: Works seamlessly with lazy loading via onLazyLoad
 *
 * @example
 * // ✅ SIMPLEST: One-line setup
 * export class TenantsComponent {
 *   readonly tenantsTable = inject(TableState<TenantDto>);
 *   readonly filterForm = new FormGroup({
 *     isActive: new FormControl<boolean | null>(null),
 *     searchTerm: new FormControl('')
 *   });
 *
 *   ngOnInit() {
 *     // Backend: GetAllTenantsQuery extends QueryParamsBase
 *     // NSwag: getAllTenants(isActive?, pageNumber?, pageSize?, orderBy?, searchTerm?)
 *     this.tenantsTable
 *       .connectSource(this.api.getAllTenants.bind(this.api))
 *       .withFilter(this.filterForm);
 *   }
 * }
 *
 * @example
 * // HTML: PrimeNG Table with lazy loading
 * <p-table
 *   [value]="tenantsTable.items()"
 *   [lazy]="true"
 *   (onLazyLoad)="tenantsTable.onLazyLoad($event)"
 *   [loading]="tenantsTable.status() === 'loading'"
 *   [totalRecords]="tenantsTable.totalCount()"
 *   [paginator]="true"
 *   [rows]="10"
 * />
 */
@Injectable()
export class TableState<TDto> {
  // ============ DEPENDENCIES ============
  private readonly destroyRef = inject(DestroyRef);

  // ============ STATE SIGNALS ============
  readonly page = signal(1);
  readonly pageSize = signal(10);
  readonly first = signal(0); // PrimeNG index
  readonly sortField = signal<string | undefined>(undefined);
  readonly sortOrder = signal<number>(1); // 1: asc, -1: desc
  readonly items = signal<TDto[]>([]);
  readonly totalCount = signal(0);
  readonly status = signal<'idle' | 'loading' | 'success' | 'error'>('idle');

  // ============ PRIVATE CONFIG ============
  private filterForm?: FormGroup;
  private apiFn?: (...args: any[]) => Observable<PaginatedList<TDto>>;
  private tableRef?: Table;
  private readonly reloadTrigger = signal(0);

  constructor() {
    // Effect automatically triggered when state changes
    effect(() => {
      // Track dependencies
      this.reloadTrigger();
      this.page();
      this.pageSize();
      this.sortField();
      this.sortOrder();

      // Use untracked to avoid infinite loop
      untracked(() => {
        if (this.apiFn) {
          this.load();
        }
      });
    });
  }

  // ============ CONFIGURATION (Fluent API Style) ============

  /**
   * Binds API loading function to the table.
   *
   * **SIMPLE & REUSABLE**: Just pass the NSwag client method reference.
   * TableState handles all parameter mapping automatically based on QueryParamsBase pattern.
   *
   * @param apiFn - NSwag-generated API method that follows QueryParamsBase pattern:
   *                (...customFilters, pageNumber?, pageSize?, orderBy?, searchTerm?)
   *
   * @example
   * // ✅ SIMPLEST: Just method reference with .bind() (NO lambda needed!)
   * this.tenantsTable
   *   .connectSource(this.api.getAllTenants.bind(this.api))
   *   .withFilter(this.filterForm);
   *
   * // Backend: GetAllTenantsQuery : QueryParamsBase { bool? IsActive }
   * // NSwag: getAllTenants(isActive?, pageNumber?, pageSize?, orderBy?, searchTerm?)
   *
   * // Filter form matches backend query:
   * filterForm = new FormGroup({
   *   isActive: new FormControl<boolean | null>(null),
   *   searchTerm: new FormControl('')
   * });
   *
   * // TableState automatically calls:
   * // getAllTenants(
   * //   filterForm.value.isActive,    // Custom filter
   * //   this.page(),                   // QueryParamsBase
   * //   this.pageSize(),
   * //   this.sortField(),
   * //   filterForm.value.searchTerm
   * // )
   */
  connectSource(apiFn: (...args: any[]) => Observable<PaginatedList<TDto>>): this {
    this.apiFn = apiFn;
    return this;
  }

  /**
   * Attach a filter form with automatic debouncing.
   * Chainable method for fluent API.
   */
  withFilter(form: FormGroup, debounce: number = 500): this {
    this.filterForm = form;
    this.setupFilterListener(debounce);

    return this;
  }

  /**
   * Set initial page size.
   * Chainable method for fluent API.
   */
  withPageSize(size: number): this {
    this.pageSize.set(size);
    return this;
  }

  /**
   * Bind PrimeNG Table reference for advanced operations like reset().
   * This enables clearing PrimeNG's internal state (sort icons, etc.).
   * Chainable method for fluent API.
   *
   * @example
   * // In template: <p-table #dt ...>
   * // In component:
   * &#64;ViewChild('dt') tableRef!: Table;
   * ngAfterViewInit() {
   *   this.productsTable.withTableRef(this.tableRef);
   * }
   */
  withTableRef(tableRef: Table): this {
    this.tableRef = tableRef;
    return this;
  }

  // ============ ACTIONS ============

  /**
   * Reloads the table with current filters and pagination.
   * Useful after data changes (create/update/delete operations).
   */
  reload(): void {
    this.reloadTrigger.update((v) => v + 1);
  }

  /**
   * Resets the table to initial state:
   * - Goes back to page 1
   * - Clears all filters
   * - Clears sorting (both state and UI)
   * - Reloads data
   *
   * **IMPORTANT**: For full UI reset (sort icons), bind table reference with withTableRef()
   */
  reset(): void {
    this.page.set(1);
    this.first.set(0);
    this.sortField.set(undefined);
    this.filterForm?.reset();

    // ✅ Clear PrimeNG's internal state (sort icons, etc.)
    if (this.tableRef) {
      this.tableRef.reset();
    }
  }

  // ============ INTERNAL LOGIC ============

  private load(): void {
    if (!this.apiFn) return;

    this.status.set('loading');

    // Get all form values (preserve nulls to maintain argument order)
    const filters = this.getNormalizedFilters();

    // Separate searchTerm from custom filters for QueryParamsBase pattern
    const { searchTerm, ...customFilters } = filters;

    // Format OrderBy for System.Linq.Dynamic.Core: "FieldName asc" or "FieldName desc"
    let orderBy: string | undefined;
    if (this.sortField()) {
      const direction = this.sortOrder() === 1 ? 'asc' : 'desc';
      orderBy = `${this.sortField()} ${direction}`;
    } else {
      orderBy = undefined;
    }

    // Arguments order: ...customFilters, pageNumber, pageSize, orderBy, searchTerm
    // CRITICAL: All filter values included (even nulls) to maintain correct argument positions
    const args = [
      ...Object.values(customFilters), // Spread custom filters in form order (e.g., isActive: null)
      this.page(), // QueryParamsBase.PageNumber
      this.pageSize(), // QueryParamsBase.PageSize
      orderBy, // QueryParamsBase.OrderBy (e.g., "Name asc", "Created desc")
      searchTerm ?? undefined, // QueryParamsBase.SearchTerm
    ];

    this.apiFn(...args)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (res) => {
          this.items.set(res.items);
          this.totalCount.set(res.totalCount);
          this.status.set('success');
        },
        error: (err) => {
          console.error('Table Load Error:', err);
          // this.messageHelper.error('Could not load');
          this.status.set('error');
          this.items.set([]);
          this.totalCount.set(0);
        },
      });
  }

  /**
   * Normalizes filter values while preserving argument order.
   *
   * Converts to undefined (removes from API call):
   * - null → undefined
   * - Empty strings → undefined
   * - Empty arrays → undefined
   * - undefined stays undefined
   *
   * Preserves:
   * - false (boolean filters)
   * - 0 (numeric filters)
   *
   * This ensures correct argument positions in NSwag method calls and prevents null errors.
   *
   * @returns Object with normalized filter values (nulls converted to undefined)
   * @private
   */
  private getNormalizedFilters(): Record<string, any> {
    if (!this.filterForm) return {};

    const result: Record<string, any> = {};
    const formValues = this.filterForm.value;

    for (const key of Object.keys(formValues)) {
      const value = formValues[key];

      // Convert null, empty strings, and empty arrays to undefined
      if (value === null || value === '' || (Array.isArray(value) && value.length === 0)) {
        result[key] = undefined;
      } else {
        // Preserve false, 0, and all other values
        result[key] = value;
      }
    }

    return result;
  }

  private setupFilterListener(ms: number): void {
    this.filterForm?.valueChanges
      .pipe(
        // 1. Store the initial state of the form in memory (reference point)
        startWith(this.filterForm.value),

        debounceTime(ms),

        // 2. Compare values. Now that we have a reference,
        //    we can detect if the value is unchanged during the first reset.
        distinctUntilChanged((prev, curr) => JSON.stringify(prev) === JSON.stringify(curr)),

        // 3. Ignore the initial automatic trigger caused by startWith.
        //    This prevents double requests on page load due to PrimeNG + this listener conflict.
        skip(1),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe(() => {
        this.page.set(1);
        this.first.set(0);
        this.reload();
      });
  }

  // ============ PRIMENG BINDING ============

  /**
   * Handles PrimeNG table lazy load events (pagination, sorting).
   *
   * Usage in template:
   * ```html
   * <p-table
   *   [value]="table.items()"
   *   [lazy]="true"
   *   [paginator]="true"
   *   [rows]="table.pageSize()"
   *   [totalRecords]="table.totalCount()"
   *   [first]="table.first()"
   *   [loading]="table.status() === 'loading'"
   *   (onLazyLoad)="table.onLazyLoad($event)"
   * />
   * ```
   *
   * This method automatically:
   * - Calculates the current page from first index
   * - Updates pageSize if rows changed
   * - Updates sorting field and order
   * - Triggers data reload via effect
   */
  onLazyLoad(event: TableLazyLoadEvent): void {
    const p = Math.floor((event.first ?? 0) / (event.rows ?? 10)) + 1;
    this.page.set(p);
    this.pageSize.set(event.rows ?? 10);
    this.first.set(event.first ?? 0);

    if (event.sortField) {
      this.sortField.set(event.sortField as string);
      this.sortOrder.set(event.sortOrder ?? 1);
    }
  }
}
