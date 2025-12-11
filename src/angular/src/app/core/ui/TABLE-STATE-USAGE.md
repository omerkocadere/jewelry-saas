# TableState Service - Usage Guide

## Overview

`TableState` is a reusable service for managing PrimeNG table state with Angular 21 signals. Handles pagination, sorting, filtering, and loading states automatically.

**Zero-Lambda Pattern**: Pass method reference with `.bind(this.api)` - automatic parameter mapping!

---

## Quick Start

### Basic Setup

```typescript
import { Component, inject, OnInit } from '@angular/core';
import { FormControl, FormGroup } from '@angular/forms';
import { TableState } from '@core/ui';
import { Client } from '@core/api/api-client';

@Component({
  selector: 'app-tenants',
  standalone: true,
  template: `
    <form [formGroup]="filterForm">
      <input formControlName="searchTerm" placeholder="Search" />
      <p-select formControlName="isActive" [options]="statusOptions" />
    </form>

    <p-table
      [value]="tenantsTable.items()"
      [lazy]="true"
      [paginator]="true"
      [rows]="tenantsTable.pageSize()"
      [totalRecords]="tenantsTable.totalCount()"
      [first]="tenantsTable.first()"
      [loading]="tenantsTable.status() === 'loading'"
      (onLazyLoad)="tenantsTable.onLazyLoad($event)"
    >
      <ng-template #body let-tenant>
        <tr>
          <td>{{ tenant.name }}</td>
          <td>{{ tenant.isActive ? 'Active' : 'Inactive' }}</td>
        </tr>
      </ng-template>
    </p-table>

    <button (click)="tenantsTable.reload()">Refresh</button>
    <button (click)="tenantsTable.reset()">Reset</button>
  `,
})
export class TenantsComponent implements OnInit {
  private readonly api = inject(Client);
  readonly tenantsTable = inject(TableState<TenantDto>);

  filterForm = new FormGroup({
    searchTerm: new FormControl(''),
    isActive: new FormControl<boolean | null>(null),
  });

  statusOptions = [
    { label: 'All', value: null },
    { label: 'Active', value: true },
    { label: 'Inactive', value: false },
  ];

  ngOnInit() {
    this.tenantsTable
      .connectSource(this.api.getAllTenants.bind(this.api))
      .withFilter(this.filterForm);
  }
}
```

---

## Backend Pattern (QueryParamsBase)

### Backend

```csharp
public record QueryParamsBase {
    public int? PageNumber { get; set; }
    public int? PageSize { get; set; }
    public string? OrderBy { get; init; }
    public string? SearchTerm { get; init; }
}

public record GetAllTenantsQuery : QueryParamsBase {
    public bool? IsActive { get; init; }
}
```

### NSwag Client

```typescript
getAllTenants(
  isActive?: boolean,
  pageNumber?: number,
  pageSize?: number,
  orderBy?: string,
  searchTerm?: string
): Observable<PaginatedList<TenantDto>>
```

---

## Core Features

### State Signals (Readonly)

```typescript
page(); // Current page (1-based)
pageSize(); // Items per page
first(); // PrimeNG first index (0-based)
sortField(); // Current sort column
sortOrder(); // 1 = asc, -1 = desc
items(); // Current page items
totalCount(); // Total records
status(); // 'idle' | 'loading' | 'success' | 'error'
```

### Methods

```typescript
// Connect API + filter form
connectSource(apiFn, options?: { form?, debounce? }): this

// Attach filter form (chainable)
withFilter(form: FormGroup, debounce = 500): this

// Set page size (chainable)
withPageSize(size: number): this

// Reload current page
reload(): void

// Reset to page 1 + clear filters
reset(): void

// PrimeNG event handler
onLazyLoad(event: TableLazyLoadEvent): void
```

---

## Common Patterns

### 1. With Filter Form

```typescript
ngOnInit() {
  this.tenantsTable
    .connectSource(this.api.getAllTenants.bind(this.api))
    .withFilter(this.filterForm);
}
```

### 2. Without Filter

```typescript
ngOnInit() {
  this.usersTable.connectSource(this.api.getUsers.bind(this.api));
}
```

### 3. Custom Debounce + Page Size

```typescript
ngOnInit() {
  this.usersTable
    .connectSource(this.api.getUsers.bind(this.api))
    .withFilter(this.filterForm, 1000)
    .withPageSize(25);
}
```

### 4. Multiple Tables

```typescript
export class DashboardComponent implements OnInit {
  private readonly api = inject(ApiClient);

  readonly usersTable = inject(TableState<UserDto>);
  readonly ordersTable = inject(TableState<OrderDto>);

  usersFilterForm = new FormGroup({
    /* ... */
  });
  ordersFilterForm = new FormGroup({
    /* ... */
  });

  ngOnInit() {
    this.usersTable
      .connectSource(this.api.getUsers.bind(this.api))
      .withFilter(this.usersFilterForm);

    this.ordersTable
      .connectSource(this.api.getOrders.bind(this.api))
      .withFilter(this.ordersFilterForm);
  }
}
```

### 5. Manual State Access

```typescript
get isLoading() {
  return this.usersTable.status() === 'loading';
}

get totalPages() {
  return Math.ceil(this.usersTable.totalCount() / this.usersTable.pageSize());
}

// Change page manually
this.usersTable.page.set(3);

// Change sort
this.usersTable.sortField.set('name');
this.usersTable.sortOrder.set(-1);
```

### 6. Effect-based Reactions

```typescript
import { effect } from '@angular/core';

constructor() {
  effect(() => {
    const status = this.usersTable.status();
    if (status === 'error') {
      console.error('Table loading failed!');
    }
  });
}
```

### 7. Bulk Actions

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

---

## Important Notes

### ⚠️ CRITICAL: Always use `.bind(this.api)`

```typescript
// ✅ CORRECT
this.usersTable.connectSource(this.api.getUsers.bind(this.api));

// ❌ WRONG - loses 'this' context
this.usersTable.connectSource(this.api.getUsers);
```

**Why?** Method reference without `.bind()` loses the `this` context, causing `TypeError: Cannot read properties of undefined`.

### Best Practices

1. ✅ Always use `.bind(this.api)` with method references
2. ✅ Specify generic type: `inject(TableState<UserDto>)`
3. ✅ Use `private readonly` for table instances
4. ✅ Connect in `ngOnInit`, not constructor
5. ✅ Set debounce 300-500ms for filter forms
6. ✅ Use `status()` signal for loading/error UI
7. ⚠️ Don't manipulate signals directly - use `reload()` and `reset()`

### Troubleshooting

**"inject() can only be used in injection context"**

```typescript
// ✅ Correct - top level
export class UsersComponent {
  private readonly table = inject(TableState<UserDto>);
}

// ❌ Wrong - inside method
ngOnInit() {
  const table = inject(TableState); // Error!
}
```

**Filter form not triggering reload**

```typescript
// Make sure debounce is set
this.usersTable.connectSource(api.bind(this.api), {
  form: this.filterForm,
  debounce: 500,
});
```

---

## Performance Tips

- Debounce filter inputs (prevents excessive API calls)
- Use OnPush change detection (works perfectly with signals)
- Server-side sorting/filtering (TableState is designed for this)

---

**Happy Table Management! 🚀**
