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

## Infinite Scroll (grid / card view)

For a card grid that loads more as the user scrolls (instead of a paginator), `TableState`
**accumulates** pages. The accumulation is a lazy `linkedSignal` derived purely from the
paged response (`pageNumber` / `hasNextPage`), so consumers that don't read it pay nothing,
and **no `effect`/`untracked` is used**.

| Member | Description |
|--------|-------------|
| `accumulatedItems` | `Signal<T[]>`: all items loaded via sequential `loadMore()`. Resets on a fresh page-1 load (filter / sort / `reload()`), appends on each next page. |
| `hasMore` | `computed<boolean>`: backend's `hasNextPage` — render the scroll sentinel only while true. |
| `loadMore()` | Advance one page. No-op while loading or when there is no next page, so the sentinel can fire freely. |

Pair it with the `[appInfiniteScroll]` directive (`@core/ui`) — an `IntersectionObserver`
sentinel that emits `scrolled` when it nears the viewport:

```html
@for (item of items(); track item.id) { … }

@if (table.hasMore()) {
  <div appInfiniteScroll (scrolled)="table.loadMore()" aria-hidden="true"></div>
}
<div aria-live="polite">
  @if (table.status() === 'loading') { {{ t('list.loadingMore') }} }
  @else if (!table.hasMore()) { {{ t('list.endOfResults') }} }
</div>
```

Notes:
- Read **either** `accumulatedItems()` (infinite scroll) **or** `items()` + a paginator on a
  given `TableState` instance — don't mix both paradigms on one instance.
- Show the full skeleton only on the initial load (`status === 'loading' && items().length === 0`);
  on subsequent `loadMore()` the existing cards stay and a small inline spinner shows instead.
- Buttonless by design: keyboard users scroll the page (the observer fires for them too); the
  `aria-live` region announces progress. Reference: `features/products/product-list`.

---

## After Mutations

Call `reload()` after successful create/update/delete to refresh the current page without resetting pagination:

```typescript
this.api.deleteProduct(id).subscribe(() => {
  this.selectedItems.set([]);
  this.productsTable.reload();
});
```

---

## Persistent Selection (across filters/reloads)

By default, selection resets when items change (use `linkedSignal` for this). For tables where the user
selects items across multiple filter changes or pages, use `withSelection()`:

```typescript
ngOnInit() {
  this.productsTable
    .withSelection(p => p.id)     // enable DTO-based tracking (stores full objects)
    .withFilter(this.filterForm)
    .connectSource(...);
}
```

**Two separate bindings:**

```html
<!-- PrimeNG needs current-page object references to render checkboxes correctly -->
[selection]="productsTable.pageSelection()"
(selectionChange)="productsTable.setSelection($event)"
```

```typescript
// Business logic: all selected items across ALL pages
readonly selectedProducts = this.productsTable.selection;
// → hasMixedStores, hasUnauthorizedStoreProducts, bulk delete all use this

// Count for badges / panel open condition
[open]="productsTable.selectedIds().size > 0"

// Clear after a bulk action
this.productsTable.clearSelection();
```

| Method/Property | Description |
|----------------|-------------|
| `withSelection(idSelector)` | Opt-in: enable DTO-based selection tracking |
| `pageSelection` | `computed<T[]>`: current-page DTOs that are selected — for `[selection]` binding |
| `selection` | `computed<T[]>`: ALL selected DTOs across every page — for business logic |
| `setSelection(items)` | Called from `(selectionChange)` — merges current page, preserves others |
| `clearSelection()` | Reset all selections |
| `selectedIds` | `computed<ReadonlySet<string \| number>>`: selected IDs (use `.size` for counts) |
