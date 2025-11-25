# TableState Service - Usage Guide

## Overview

`TableState` is a reusable, type-safe service for managing PrimeNG table state with Angular 21 signals. It handles pagination, sorting, filtering, and loading states automatically.

## ✅ Angular 21 Best Practices

- **Injectable Service** - Proper DI integration
- **Generic Type Support** - Full type safety
- **Signal-based** - Reactive state management
- **Automatic Cleanup** - Uses `DestroyRef` and `takeUntilDestroyed`
- **Fluent API** - Clean, chainable configuration

---

## Basic Usage

### 1. Define Your Types

```typescript
// types/user.types.ts
export interface UserDto {
  id: number;
  name: string;
  email: string;
  active: boolean;
}

export interface UserFilter {
  name?: string;
  email?: string;
  active?: boolean;
}
```

### 2. Inject in Component

```typescript
import { Component, inject, OnInit } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { TableState } from '@core/utils/table.state';
import { UsersClient } from '@core/api/api-client';

@Component({
  selector: 'app-users',
  standalone: true,
  imports: [CommonModule, ReactiveFormsModule, TableModule],
  template: `
    <form [formGroup]="filterForm">
      <input formControlName="name" placeholder="Search by name" />
      <input formControlName="email" placeholder="Search by email" />
      <p-checkbox formControlName="active" label="Active Only" />
    </form>

    <p-table
      [value]="usersTable.items()"
      [lazy]="true"
      [paginator]="true"
      [rows]="usersTable.pageSize()"
      [totalRecords]="usersTable.totalCount()"
      [first]="usersTable.first()"
      [loading]="usersTable.status() === 'loading'"
      (onLazyLoad)="usersTable.onLazyLoad($event)"
    >
      <ng-template pTemplate="body" let-user>
        <tr>
          <td>{{ user.name }}</td>
          <td>{{ user.email }}</td>
          <td>{{ user.active ? 'Yes' : 'No' }}</td>
        </tr>
      </ng-template>
    </p-table>

    <button (click)="usersTable.reload()">Refresh</button>
    <button (click)="usersTable.reset()">Reset Filters</button>
  `,
})
export class UsersComponent implements OnInit {
  private readonly api = inject(UsersClient);

  // ✅ Inject with type parameters
  readonly usersTable = inject(TableState<UserDto, UserFilter>);

  filterForm = new FormGroup({
    name: new FormControl(''),
    email: new FormControl(''),
    active: new FormControl(true),
  });

  ngOnInit() {
    // ✅ Short version - method reference (RECOMMENDED)
    this.usersTable.connectSource(this.api.getUsers);

    // ✅ With filter - use options or fluent API
    this.usersTable.connectSource(this.api.getUsers, {
      form: this.filterForm,
      debounce: 500,
    });

    // 🔥 OR use fluent API (chainable):
    this.usersTable.connectSource(this.api.getUsers).withFilter(this.filterForm, 500);
  }
}
```

---

## Advanced Features

### 1. Accessing State Signals

All state is exposed as **readonly signals**:

```typescript
export class UsersComponent {
  readonly usersTable = inject(TableState<UserDto, UserFilter>);

  // Access signals in template or component
  get currentItems() {
    return this.usersTable.items(); // TDto[]
  }

  get isLoading() {
    return this.usersTable.status() === 'loading';
  }

  get totalPages() {
    return Math.ceil(this.usersTable.totalCount() / this.usersTable.pageSize());
  }
}
```

### 2. Manual Actions

```typescript
// Reload current page
usersTable.reload();

// Reset to page 1 + clear filters
usersTable.reset();

// Change page manually (usually handled by PrimeNG)
usersTable.page.set(3);

// Change sort
usersTable.sortField.set('name');
usersTable.sortOrder.set(-1); // -1 = desc, 1 = asc
```

### 3. Without Filter Form

```typescript
ngOnInit() {
  // ✅ Shortest possible - just pass the method reference
  this.usersTable.connectSource(this.api.getUsers);

  // ⚠️ Old verbose way (still works but unnecessary):
  // this.usersTable.connectSource(
  //   (page, size, filter, sort, asc) => this.api.getUsers(page, size, filter, sort, asc)
  // );
}
```

### 4. Custom Debounce

```typescript
ngOnInit() {
  // ✅ Shortest - method reference with options
  this.usersTable.connectSource(this.api.getUsers, {
    form: this.filterForm,
    debounce: 1000  // Wait 1 second before searching
  });

  // ✅ OR fluent API for chaining
  this.usersTable
    .connectSource(this.api.getUsers)
    .withFilter(this.filterForm, 1000)
    .withPageSize(25);
}
```

### 5. Effect-based Reactions

```typescript
import { effect } from '@angular/core';

export class UsersComponent {
  readonly usersTable = inject(TableState<UserDto, UserFilter>);

  constructor() {
    // React to status changes
    effect(() => {
      const status = this.usersTable.status();

      if (status === 'error') {
        console.error('Table loading failed!');
      }

      if (status === 'success') {
        console.log('Loaded items:', this.usersTable.items().length);
      }
    });
  }
}
```

---

## Multiple Tables in One Component

```typescript
export class DashboardComponent implements OnInit {
  private readonly api = inject(ApiClient);

  // ✅ Multiple instances with different types
  readonly usersTable = inject(TableState<UserDto, UserFilter>);
  readonly ordersTable = inject(TableState<OrderDto, OrderFilter>);
  readonly productsTable = inject(TableState<ProductDto, ProductFilter>);

  usersFilterForm = new FormGroup({
    /* ... */
  });
  ordersFilterForm = new FormGroup({
    /* ... */
  });
  productsFilterForm = new FormGroup({
    /* ... */
  });

  ngOnInit() {
    // ✅ Super short - method references!
    this.usersTable.connectSource(this.api.getUsers, { form: this.usersFilterForm });
    this.ordersTable.connectSource(this.api.getOrders, { form: this.ordersFilterForm });
    this.productsTable.connectSource(this.api.getProducts, { form: this.productsFilterForm });
  }
}
```

---

## Testing

```typescript
import { TestBed } from '@angular/core/testing';
import { TableState } from './table.state';
import { MessageHelper } from '../services/message.helper';

describe('TableState', () => {
  let service: TableState<{ id: number; name: string }, { name?: string }>;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [TableState, { provide: MessageHelper, useValue: mockMessageHelper }],
    });

    service = TestBed.inject(TableState);
  });

  it('should initialize with default values', () => {
    expect(service.page()).toBe(1);
    expect(service.pageSize()).toBe(10);
    expect(service.items()).toEqual([]);
    expect(service.status()).toBe('idle');
  });

  it('should load data when connectSource is called', () => {
    const mockData = { items: [{ id: 1, name: 'Test' }], totalCount: 1 };
    const apiFn = jasmine.createSpy().and.returnValue(of(mockData));

    service.connectSource(apiFn);

    expect(service.items()).toEqual(mockData.items);
    expect(service.totalCount()).toBe(1);
    expect(service.status()).toBe('success');
  });
});
```

---

## API Reference

### Signals (Readonly)

| Signal       | Type                                                  | Description                   |
| ------------ | ----------------------------------------------------- | ----------------------------- |
| `page`       | `Signal<number>`                                      | Current page (1-based)        |
| `pageSize`   | `Signal<number>`                                      | Items per page                |
| `first`      | `Signal<number>`                                      | PrimeNG first index (0-based) |
| `sortField`  | `Signal<string \| undefined>`                         | Current sort column           |
| `sortOrder`  | `Signal<number>`                                      | 1 = asc, -1 = desc            |
| `items`      | `Signal<TDto[]>`                                      | Current page items            |
| `totalCount` | `Signal<number>`                                      | Total record count            |
| `status`     | `Signal<'idle' \| 'loading' \| 'success' \| 'error'>` | Loading state                 |

### Methods

#### `connectSource(apiFn, options?)`

Connect API endpoint and optional filter form.

```typescript
connectSource(
  apiFn: (
    page: number,
    size: number,
    filter: TFilter,
    sort?: string,
    asc?: boolean
  ) => Observable<PaginatedList<TDto>>,
  options?: {
    form?: FormGroup;
    debounce?: number;
  }
): this  // Returns this for chaining
```

#### `withFilter(form, debounce?)`

Attach a filter form with automatic debouncing. **Chainable.**

```typescript
withFilter(form: FormGroup, debounce: number = 500): this
```

#### `withPageSize(size)`

Set initial page size. **Chainable.**

```typescript
withPageSize(size: number): this
```

#### `reload()`

Reload current page with current filters.

```typescript
reload(): void
```

#### `reset()`

Reset to page 1, clear filters, and reload.

```typescript
reset(): void
```

#### `onLazyLoad(event)`

PrimeNG event handler for pagination/sorting.

```typescript
onLazyLoad(event: TableLazyLoadEvent): void
```

---

## Migration from `new TableState()`

### Before (❌ Old Pattern)

```typescript
export class UsersComponent {
  table = new TableState<UserDto, UserFilter>();
}
```

### After (✅ New Pattern)

```typescript
export class UsersComponent {
  private readonly table = inject(TableState<UserDto, UserFilter>);
}
```

**Benefits:**

- ✅ Proper Angular DI
- ✅ Testable with mocks
- ✅ No injection context issues
- ✅ Follows Angular 21 best practices

---

## Common Patterns

### 1. Fluent API Chaining (🔥 Recommended)

```typescript
ngOnInit() {
  // ✅ Shortest possible - method reference
  this.usersTable
    .connectSource(this.api.getUsers)
    .withFilter(this.filterForm, 500)
    .withPageSize(25);
}
```

### 2. Export to Excel

```typescript
exportToExcel() {
  const allFilters = this.usersTable.cleanFilterValues();

  this.api.exportUsers(allFilters).subscribe(blob => {
    saveAs(blob, 'users.xlsx');
  });
}
```

### 3. Bulk Actions

```typescript
selectedUsers = signal<UserDto[]>([]);

deleteSelected() {
  const ids = this.selectedUsers().map(u => u.id);

  this.api.deleteUsers(ids).subscribe(() => {
    this.selectedUsers.set([]);
    this.usersTable.reload();
  });
}
```

### 4. Computed Totals

```typescript
totalActiveUsers = computed(() => this.usersTable.items().filter((u) => u.active).length);
```

---

## API Comparison: Three Ways to Connect

### 1. Method Reference (🔥 BEST - Shortest)

```typescript
// ✅ Clean and simple - just pass the method
this.usersTable.connectSource(this.api.getUsers);

// ✅ With options
this.usersTable.connectSource(this.api.getUsers, {
  form: this.filterForm,
  debounce: 500,
});

// ✅ Fluent chaining
this.usersTable.connectSource(this.api.getUsers).withFilter(this.filterForm, 500);
```

**Why best?**

- 🎯 **Shortest syntax** - No lambda overhead
- 📖 **Most readable** - Clear intent
- ⚡ **Slightly faster** - No wrapper function
- 🔧 **Easy to refactor** - Change method name in one place

---

### 2. Lambda Function (Old Way - Still Works)

```typescript
// ⚠️ Verbose but explicit
this.usersTable.connectSource((page, size, filter, sort, asc) =>
  this.api.getUsers(page, size, filter, sort, asc)
);
```

**When to use?**

- Need to transform parameters
- Custom logic before API call
- Debugging specific calls

---

### 3. Options Object vs Fluent API

```typescript
// ✅ Options - good for simple cases
this.usersTable.connectSource(this.api.getUsers, {
  form: this.filterForm,
  debounce: 500,
});

// ✅ Fluent - good for complex cases
this.usersTable.connectSource(this.api.getUsers).withFilter(this.filterForm, 500).withPageSize(25);
```

---

## Best Practices

1. ✅ **Use method reference** - `connectSource(this.api.getUsers)` not lambda
2. ✅ **Always specify generic types** - `TableState<UserDto, UserFilter>`
3. ✅ **Use private/readonly** - `private readonly table = inject(...)`
4. ✅ **Connect in ngOnInit** - Not in constructor
5. ✅ **Set debounce for filter forms** - Usually 300-500ms
6. ✅ **Use status signal** - Show loading/error states in UI
7. ✅ **Prefer fluent API** - More readable for complex setups
8. ⚠️ **Don't manipulate signals directly** - Use `reload()` and `reset()` methods

---

## Troubleshooting

### Issue: "inject() can only be used in injection context"

**Solution:** Make sure you're calling `inject(TableState)` at the top level of the component, not inside methods:

```typescript
// ✅ Correct
export class UsersComponent {
  private readonly table = inject(TableState<UserDto, UserFilter>);
}

// ❌ Wrong
export class UsersComponent {
  ngOnInit() {
    const table = inject(TableState); // Error!
  }
}
```

### Issue: Generic types not inferred

**Solution:** Always explicitly provide type parameters:

```typescript
// ✅ Correct
inject(TableState<UserDto, UserFilter>);

// ❌ Wrong (loses type safety)
inject(TableState);
```

### Issue: Filter form not triggering reload

**Solution:** Make sure `valueChanges` is working and debounce is set:

```typescript
this.usersTable.connectSource(api, {
  form: this.filterForm,
  debounce: 500, // Required!
});
```

---

## Performance Tips

1. **Debounce filter inputs** - Prevents excessive API calls
2. **Use OnPush change detection** - Works perfectly with signals
3. **Virtual scrolling** - For very large datasets (PrimeNG virtualScroll)
4. **Lazy load columns** - Don't fetch unused data
5. **Server-side sorting/filtering** - TableState is designed for this

---

**Happy Table Management! 🚀**
