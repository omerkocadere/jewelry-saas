import { DestroyRef, effect, inject, Injectable, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormGroup } from '@angular/forms';
import { TableLazyLoadEvent } from 'primeng/table';
import { Observable } from 'rxjs';
import { debounceTime } from 'rxjs/operators';
import { PaginatedList } from '../models';
import { MessageHelper } from '../services';

/**
 * TableState - Reusable table state management service
 *
 * Angular 21 best practice: Injectable service with generic type support
 *
 * @example
 * // In component:
 * export class UsersComponent {
 *   private readonly usersTable = inject(TableState<UserDto, UserFilter>);
 *
 *   ngOnInit() {
 *     this.usersTable.connectSource(
 *       (page, size, filter, sort, asc) =>
 *         this.api.getUsers(page, size, filter, sort, asc),
 *       { form: this.filterForm, debounce: 500 }
 *     );
 *   }
 * }
 */
@Injectable()
export class TableState<TDto, TFilter = Record<string, unknown>> {
  // ============ DEPENDENCIES ============
  private readonly destroyRef = inject(DestroyRef);
  private readonly messageHelper = inject(MessageHelper);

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
  private loadFn?: () => Observable<PaginatedList<TDto>>;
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
        if (this.loadFn) {
          this.load();
        }
      });
    });
  }

  // ============ CONFIGURATION (Fluent API Style) ============

  /**
   * Binds API loading function to the table.
   *
   * @example
   * // ✅ Shorthand - method reference
   * this.usersTable.connectSource(this.api.getUsers);
   *
   * // ✅ With filter form and debounce
   * this.usersTable.connectSource(this.api.getUsers, {
   *   form: this.filterForm,
   *   debounce: 500
   * });
   */
  connectSource(
    apiFn: (
      page: number,
      size: number,
      filter: TFilter,
      sort?: string,
      asc?: boolean
    ) => Observable<PaginatedList<TDto>>,
    options?: { form?: FormGroup; debounce?: number }
  ): this {
    if (options?.form) {
      this.filterForm = options.form;
      this.setupFilterListener(options.debounce ?? 500);
    }

    this.loadFn = () =>
      apiFn(
        this.page(),
        this.pageSize(),
        this.cleanFilterValues(),
        this.sortField(),
        this.sortOrder() === 1
      );

    // Initial load
    this.reload();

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

  // ============ ACTIONS ============

  reload(): void {
    this.reloadTrigger.update((v) => v + 1);
  }

  reset(): void {
    this.page.set(1);
    this.first.set(0);
    this.filterForm?.reset();
    this.reload();
  }
  // ============ INTERNAL LOGIC ============

  private load(): void {
    if (!this.loadFn) return;

    this.status.set('loading');

    this.loadFn()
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

  // Helper to clean null/undefined values
  private cleanFilterValues(): TFilter {
    if (!this.filterForm) return {} as TFilter;

    const out: any = {};
    const val = this.filterForm.value;

    for (const key of Object.keys(val)) {
      const v = val[key];
      // Exclude empty array, null, undefined, empty string
      if (v !== null && v !== undefined && v !== '' && !(Array.isArray(v) && v.length === 0)) {
        out[key] = v;
      }
    }
    return out;
  }

  private setupFilterListener(ms: number): void {
    this.filterForm?.valueChanges
      .pipe(debounceTime(ms), takeUntilDestroyed(this.destroyRef))
      .subscribe(() => {
        this.page.set(1);
        this.first.set(0);
        this.reload();
      });
  }

  // ============ PRIMENG BINDING ============

  // In HTML: (onLazyLoad)="table.onLazyLoad($event)"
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
