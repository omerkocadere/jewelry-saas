# TableState Usage Guide

`TableState<TDto>` manages PrimeNG lazy table state — pagination, sorting, filtering, and loading — using Angular 21 signals and `rxResource`.

---

## Setup

Provide per-component (not root-level) and include `TableStateDirective` for template bindings:

```typescript
@Component({
  imports: [TableModule, TableStateDirective, /* ... */],
  providers: [TableState],
})
export class ProductsComponent implements OnInit {
  private readonly api = inject(ProductsClient);
  readonly productsTable = inject(TableState<ProductDto>);

  readonly filterForm = new FormGroup({
    searchTerm: new FormControl(''),
    categoryId: new FormControl<number | null>(null),
  });

  ngOnInit() {
    this.productsTable
      .withFilter(this.filterForm)
      .connectSource((f, args) =>
        this.api.getProducts(f.categoryId, ...args)
      );
  }
}
```

---

## Template

```html
<p-table
  [value]="productsTable.items()"
  [lazy]="true"
  [paginator]="true"
  [rows]="productsTable.pageSize()"
  [totalRecords]="productsTable.totalCount()"
  [first]="productsTable.first()"
  [loading]="productsTable.status() === 'loading'"
  (onLazyLoad)="productsTable.onLazyLoad($event)"
>
  ...
</p-table>
```

---

## Two Connection Patterns

### With filter form (most common)

Use when the table has filter criteria that map to API parameters. `criteria` receives form values with `null` converted to `undefined`.

```typescript
this.productsTable
  .withFilter(this.filterForm)
  .connectSource((f, args) =>
    this.api.getProducts(f.categoryId, f.state, ...args)
  );
```

`args` is `[pageNumber, pageSize, orderBy, searchTerm]` — spread it as the last arguments to match NSwag-generated signatures.

### Without filter form

Use for simple lists with no filter criteria (pagination and sorting only).

```typescript
this.recentTable.connectSource((args) =>
  this.api.getRecentProducts(...args)
);
```

---

## Filter Options

```typescript
this.productsTable
  .withFilter(this.filterForm, {
    debounceMs: 500,        // default: 500
    minSearchLength: 2,     // suppress API call until searchTerm reaches N chars
    minCriteriaLength: 2,   // suppress API call if any text field is too short
    searchFieldName: 'searchTerm', // form field treated as searchTerm
  })
  .connectSource((f, args) => ...);
```

Show a warning when criteria are too short:

```html
@if (productsTable.shortCriteriaWarning()) {
  <small>Enter at least {{ productsTable.minCriteriaLengthValue() }} characters.</small>
}
```

---

## API Reference

### Signals (read-only in templates)

| Signal | Type | Description |
|---|---|---|
| `items()` | `TDto[]` | Current page items |
| `totalCount()` | `number` | Total record count |
| `status()` | `'idle' \| 'loading' \| 'success' \| 'error'` | Loading state |
| `page()` | `number` | Current page (1-based) |
| `pageSize()` | `number` | Items per page |
| `first()` | `number` | PrimeNG first index (0-based) |
| `sortField()` | `string \| undefined` | Active sort column |
| `shortCriteriaWarning()` | `boolean` | True when a text criterion is below `minCriteriaLength` |

### Methods

| Method | Description |
|---|---|
| `onLazyLoad(event)` | Wire to `(onLazyLoad)` on `p-table` |
| `reload()` | Refresh current page |
| `reset()` | Reset to page 1, clear filters and sort |
| `withPageSize(n)` | Set initial page size (chainable) |
| `withTableRef(table)` | Bind `p-table` reference for full reset |

---

## Multiple Tables

```typescript
readonly usersTable = inject(TableState<UserDto>);
readonly ordersTable = inject(TableState<OrderDto>);

ngOnInit() {
  this.usersTable
    .withFilter(this.usersFilterForm)
    .connectSource((f, args) => this.api.getUsers(f.role, ...args));

  this.ordersTable
    .withFilter(this.ordersFilterForm)
    .connectSource((f, args) => this.api.getOrders(f.status, ...args));
}
```

Provide both in the component's `providers` array: `providers: [TableState, TableState]` is not valid — use separate tokens or wrap each in a dedicated child component.

---

## Grid / Card View (standalone p-paginator)

When the view uses a `p-paginator` outside a `p-table` (e.g. a card/grid layout), wire `onPageChange` directly to `TableState`:

```html
<p-paginator
  [first]="productsTable.first()"
  [rows]="productsTable.pageSize()"
  [totalRecords]="productsTable.totalCount()"
  [rowsPerPageOptions]="[10, 25, 50]"
  (onPageChange)="productsTable.onPageChange($event)"
/>
```

No component method needed — `onPageChange` is built into `TableState`.

---

## After Mutations

Call `reload()` after successful create/update/delete to refresh the current page without resetting pagination:

```typescript
this.api.deleteProduct(id).subscribe(() => {
  this.selectedItems.set([]);
  this.productsTable.reload();
});
```
