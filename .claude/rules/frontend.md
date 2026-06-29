---
paths:
  - "src/angular/**"
---

# Frontend Rules (Angular 22)

Loads when working under `src/angular/**`. Core conventions live in `.claude/CLAUDE.md`.

**Angular framework guidance → invoke the `angular-developer` skill** before non-trivial Angular work (official standards + CLI MCP + `ng` usage). **PrimeNG → #primeng MCP.** The conventions below are KuyumSmart-specific.

**Modernize on touch (project policy):** the codebase was scaffolded on Angular 21 — when you edit an existing Angular file, modernize it with the official migration schematics (list → skill's `references/migrations.md`), **scoped to the file you touch** via `--path`; don't sweep unrelated files. App is already zoneless — no OnPush/zoneless migration needed.

**Structure:** `core/` (singletons: auth, state, interceptors, i18n, layout; `core/api/` = NSwag client) · `features/` (lazy-loaded) · `shared/` (reusable). Path aliases: `@core/*`, `@features/*`, `@shared/*`.

## TableState (lazy p-table)

Every `p-table` with `[lazy]="true"` **must** use `TableState<TDto>` from `@core/ui` (provide it in the component). Never manage pagination/sorting/filter-debouncing manually.

```typescript
readonly productsTable = inject(TableState<ProductDto>);
ngOnInit() {
  this.productsTable.withFilter(this.filterForm)             // omit withFilter for filter-less tables
    .connectSource((f, args) => this.api.getProducts(f.categoryId, ...args));
}
```

`args` is `[pageNumber, pageSize, orderBy, searchTerm]` — spread last to match NSwag signatures. Full guide: `src/angular/src/app/core/ui/TABLE-STATE-USAGE.md`.

## CoreContext & Helpers

Inject `CoreContext` instead of PrimeNG services directly: `core.session`, `core.busy`, `core.msg` (toast — **not** `toast`), `core.error`, `core.confirm`, `core.can('perm')`, `core.canAny(...)`. Underlying helpers (`ToastHelper`, `ConfirmDialogHelper`, `GlobalDialogHelper`) handle ExpressionChanged errors, type-to-confirm, and global modals.

## i18n (Transloco)

`@jsverse/transloco`; languages `en-US` (default), `tr-TR`, `de-DE`; files `src/angular/public/assets/i18n/{lang}.json`. Use `injectT()`: `t('products.title')` in template, `this.t('key', { count: 5 })` in TS.

## Styling

> **Always consult `docs/DESIGN-SYSTEM.md`** before writing UI — colors, components, and the **error/empty state standards (Section 17)** every page must follow. Never invent ad-hoc error/empty designs.

PrimeNG for interactive components, Tailwind v4 for layout/spacing/color.

## API & Errors

NSwag methods return RxJS Observables. Data loading → `rxResource` / `toSignal()`; local state → `signal`; derived → `computed`; synced dependent → `linkedSignal`; mutations & navigation → `subscribe`. Backend failures surface as `ApiException`; read the code via `error.result.errors[0].code`. Set the `SUPPRESS_ERROR_TOAST` `HttpContext` token to suppress the global error interceptor's auto-toast when handling inline.
