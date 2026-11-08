---
paths:
  - "src/angular/**"
---

# Frontend rules

**Modernize on touch:** run the official migration schematics on the file you edit, scoped with `--path`; never
sweep unrelated files.

## `shared/` and barrels

- Used by two or more features (or `core/layout`) → `shared/`; by one feature → that feature's folder, at its
  consumers' nearest common ancestor; only by `core/` → `core/`.
- Generic UI with no domain in it → `shared/ui/`, imported through `@shared/ui`. A domain's reusable pieces →
  `shared/{domain}/`, imported by file or their own barrel, never through `@shared/ui` (`app.ts` loads that barrel
  eagerly, so all of it ships on every cold load).
- **Never import a barrel from a lazy `*.routes.ts`**: the bundler hoists its whole closure into the initial chunk.
  Import the guard's own file, not `@core/auth`. Only the build's chunk table shows it.

## Generated API client

→ `docs/platform/API-CLIENT.md`

- Read → `rxResource({ params, stream })`. Command → `await lastValueFrom(...)`, never a resource.
- "Fetch nothing yet" → `params` returns `undefined`; `null` sends the request, and `of([])` / `EMPTY` in `stream`
  fake it.
- A re-read that completes a command (the row a parent needs once the write has landed) is awaited the same way and
  handed back with the screen resource's `.set`, never a `reload()`. Reference: `ikas-order-drawer`.
- Read a resource with `valueOr(resource, fallback)` hoisted to a field (it builds a computed). A value that must
  stay visible while the next request is out (rows, counts beside a picker) is `heldValue(resource)`, never a
  hand-rolled `linkedSignal`.

## Lists

Every `p-table` with `[lazy]="true"` uses `TableState<TDto>` (`@core/ui`), provided in the component and wired
with `connectSource`; never hand-roll paging, sorting or filter debouncing. Copy `order-list`, and annotate the
`params` return type with the generated `Get…Params`. A new list page is a `p-table` page like `order-list` with
its side-menu row; a drawer to choose records from is, on the desk, a wide drawer of `p-table`s.

- `defaults()` is a factory, not a shared constant, and `clear` restores it, not empty values.
- Signals read inside `params` need no `reload()` and no page reset; a signal read outside `params` does.
- Two fields that must move together (tenant → user) take one model write, bound with `(valueChange)`, not
  `[formField]`.
- A period picker is the list's tab, not a filter: out of `criteria`, read in `params` (`ikas-orders`).
- Anything beside the table that asks the same question (counts, a summary) reads `appliedCriteria`.
- A switch's off state is `null`, never `false` (`isFilterValueActive` counts `false` as a filter): type it
  `true | null`, written through `ngModel` + a handler.
- Template: `[(first)]` / `[(rows)]` and `(onSort)`; never `onLazyLoad` or `[sortField]`.
- A page list's table takes `appViewportFit`, wired as `order-list` does; only a table inside a drawer, a tab, a
  widget or a section of a longer page takes `data-no-viewport-fit="why"`. Never a fixed `calc(100vh - Nrem)`.
- Every filtered list sits in `app-filter-panel`; its `[filterBar]` holds one server-side search box plus the quick
  filters that stay in reach while folded. Read `backend.md` → **Search boxes** first.

**Lookup data has one owner.** Categories, stores, tenant settings, tenant users and category margins come from
`LookupData` (`@core/data/lookup-data`); never a second resource for them.

- After a partial settings save call `patchTenantSettings(patch)`; `refresh()` is for identity changes.
- Fetch users directly only for a **different** tenant than the session's, once that tenant is chosen.

## Cross-cutting services

- Never inject PrimeNG's `MessageService` / `ConfirmationService`: use `ToastHelper`, `ConfirmDialogHelper` and
  `FileDownloadHelper` (`@core/ui`).
- Gate UI through `SessionStore`'s role and module methods, mirroring the backend's checks; there are no permission
  strings.
- Plan modules: `canUseModule(m)` restates the server's gate; the menu's behaviour is in
  `docs/SUBSCRIPTION-BILLING-SYSTEM.md` → Frontend mirror.
  - Routes are closed by default: a counter route goes in its routes file's `Core` group (one empty-path parent
    behind `moduleGuard('Core')`), placed *after* the plan-free routes, because the guard redirects.
  - A menu row belongs to `Core` unless it or its group names another module or `null`.
  - Anything that loads at startup asks `canUseModule` first (as `LookupData` does), or a Marketplace-only tenant
    opens on a row of 403 toasts.

## i18n

Translate with `injectT()`: `t('key')` in a template, `this.t('key', { count })` in TypeScript.

## Mobile-first

- Wide content scrolls inside its own container, never the page body: a `p-table` that pushes the page sideways is
  a bug.
- The primary action stays reachable in a sticky bar at the bottom of the viewport, not a footer that scrolls away.
- Breakpoints answer the container, not the viewport: the open sidebar takes ~224 px, so `md:grid-cols-6` fires at
  150 px columns. Measure the container.
- Use what exists: `NavigationStore.isMobile`, `mediaQuerySignal(BREAKPOINT.*)` (`@core/utils`), `p-drawer` +
  `appScrollBlocker`.
- A label that won't fit gets `[iconOnly]` + `aria-label`, never `hidden lg:inline`. Never give a control a bigger
  `size` for mobile; `src/styles/touch.css` fixes only what a finger needs.

## Styling

Read `docs/platform/DESIGN-SYSTEM.md` before writing UI: it owns the colours, button and panel shapes, sizes, and the
two error/empty-state shapes. Never invent a third.
A PrimeNG component first, hand-built markup only as a fallback (`pt` carries classes onto inner elements);
colour comes from the design system's semantic names, never a raw palette class.

## API errors

- The RFC 9457 body on `error.error` is `ApiProblem` (`@core/interceptors/error/http-utils`); `errors` holds one
  array per field, keyed by camel-cased JSON path (`images[0].file`). A wrong type is fixed in the OpenAPI document
  (`Api/Extensions/OpenApiExtensions.cs`), never re-declared.
- The global interceptor is the default reporter (a 400 that names fields is toasted, a 500 gets a dialog): never
  write error plumbing to get a toast. Claim a failure with `suppressErrors()` (`@core/interceptors`), never a
  hand-built `HttpContext`: `'fields'` silences only that toast (`submitToApi` sets it); `'all'` (the default)
  silences dialogs too, for an expected failure like the startup session probe's 401.
- A request whose failure the screen already shows (an `<app-load-error>` with retry, a lookup where "not found" is
  the answer) passes `suppressErrors()`. Re-check whenever a template gains an `<app-load-error>`.

## Forms

Every form is Signal Forms; no `FormGroup`. References: `login` (page), `inventory-scan-list` (filter),
`product-form-dialog` (complex dialog).

- Import `SIGNAL_FORM` (`@shared/forms`), not the pieces: it carries `ResetOnDialogClose`, without which a reopened
  `p-dialog` shows "required" on blank inputs.
- Submit with `submitToApi` (`@shared/forms`): no try/catch. When the action needs the server's answer use
  `submitForBody` (`{ failure } | { body }`), never a `tap` writing into a `let`.
- `<app-field-error>` on an input always takes `[label]`, and every form ends with a root
  `<app-field-error [field]="form" />`.
- Gate `required` with `requiredWhenTouched`, never a bare `required()`.
- Bound a `p-inputnumber` with `atLeast` / `atMost` (`@shared/forms`), never `min()` / `max()` or a template
  `[min]` / `[max]` (PrimeNG moves the typed figure on blur); only `[min]="0"` is safe. The same holds for an
  `ngModel` box (`pure-gold-rate`).
- Whatever runs after a successful submit (navigation, session refresh) needs its own try/catch: `FormRoot.onSubmit`
  doesn't await `submit()`.

## Standalone controls

- A control outside a form uses `ngModel`: `[(ngModel)]="sig"` (signal uncalled).
- Split into `[ngModel]` + `(ngModelChange)` only for a real handler (a server call, a persist, an optimistic write
  that reverts, a value owned elsewhere like `ThemeManager.preference`), never for a bare `sig.set($event)`. In the
  split form apply first and revert on failure (`ai-studio-directions.ts`).
- Inside a `<form [formRoot]>` there is no `ngModel`. A control in the form that isn't saved (a period tab, an "add a
  row" picker) is a Signal Form field: its own `form(signal)`, or a model member the submit leaves out (`sale-list`,
  `card-commissions`), disabled through the schema (`disabled(path, { when })`).
