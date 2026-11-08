---
paths:
  - "src/angular/**"
---

# Frontend Rules (Angular 22)

A rule here is something a session gets wrong while build, lint and tests stay green. What the code beside
it, a lint message, a test or a doc already says stays out, and so does a feature's design and its
measurements (→ `docs/`). For framework behaviour check `#primeng`, the `angular-developer` skill (its
`references/`) and the Angular CLI MCP — before writing, not after (CLAUDE.md).

**Modernize on touch:** bring an edited file to current idiom with the official migration schematics,
**scoped to that file** via `--path`. Don't sweep unrelated files.

**`shared/` is earned — count the consumers.**

- Two or more features (or `core/layout`) → `shared/`. One feature → that feature's folder, at its
  consumers' nearest common ancestor. Only `core/` → `core/`.
- **Generic UI** with no domain in it → `shared/ui/`, imported through the `@shared/ui` barrel.
- **A domain's reusable pieces** → `shared/{domain}/`, imported by file or through their own barrel, never
  through `@shared/ui`. `app.ts` imports that barrel eagerly, so anything in it ships on every cold load.

## Barrels — two landmines `tsc`, lint and a green build all miss

1. **Never import a barrel from a lazy `*.routes.ts`.** The bundler hoists its whole closure into the
   initial chunk: one `import { canManageStoreGuard } from '@core/auth'` took `main` from **96.9 kB to
   548.6 kB**. Import the guard's own file.
   The same goes for whatever `@shared/ui` re-exports, since `app.ts` loads it eagerly. Fix it in the
   re-exported module (as `ChartCard` does with ApexCharts behind a dynamic `import()`), not in the
   export list. Only the build's chunk table shows the regression.
2. **Never delete a barrel export because `tsc` passes.** A component array reached through
   `@shared/…` (`SIGNAL_FORM`) makes that alias the owning module of every member. Each member must
   stay exported or the prod build fails with **NG3004**.

## Generated API client

→ `docs/platform/API-CLIENT.md`

- **Read** → `rxResource({ params, stream })`.
- **Command** → `await lastValueFrom(...)`, never a resource. A resource aborts its in-flight request
  when its injection context dies, so a dialog closing mid-save would cancel the write.
- **A re-read that completes a command** (the row a parent needs once the write has landed) is
  awaited the same way. A `reload()` dies with its params. Hand the value back to the screen's
  resource with `.set`. Reference: `ikas-order-drawer`.
- **"Fetch nothing yet"** → return `undefined` from `params`. `null` is a valid param and sends the
  request. Never fake it in `stream`: `of([])` reports `resolved`, and `EMPTY` errors.

**Read a resource with `valueOr(resource, fallback)`** (`@core/utils/resource-value`; lint enforces it,
since `value()` throws in an error state). Hoist it to a field: it builds a computed. A value that must
stay visible while the next request is out (rows, counts beside a picker) is `heldValue(resource)`, never a
hand-rolled `linkedSignal`.

## TableState

Every `p-table` with `[lazy]="true"` **must** use `TableState<TDto>` from `@core/ui`, provided in the
component and wired with `connectSource`. Never hand-roll pagination, sorting or filter debouncing.
Copy a sibling list (`order-list`). Annotate the `params` return type with the generated `Get…Params`;
that is what type-checks the keys against the contract. A new list page is a `p-table` page like `order-list` and
gets its side-menu row; a drawer to choose records from is, on the desk, a wide drawer of `p-table`s.

- **`defaults()` is a factory, not a constant.** A shared object would alias cleared arrays across
  screens.
- **`clear` restores the defaults**, not empty values.
- **Signals read inside `params` need no `reload()` and no page reset.** A signal read outside
  `params` still needs its own `reload()`.
- **Two fields that must move together** (tenant → user) take one model write, bound with
  `(valueChange)` rather than `[formField]`. Two writes mean two requests.
- **A period picker is the list's tab, not a filter.** Keep it out of `criteria` and read it in
  `params`. Reference: `ikas-orders`.
- **Anything beside the table that asks the same question** (counts, a summary) reads
  `appliedCriteria`.
- **A switch's off state is `null`, never `false`.** The filter badge and "Temizle" count every value
  that is not empty, `false` included (`isFilterValueActive`), so a default `false` reads as a filtered
  list nobody filtered. Type it `true | null` and write it through `ngModel` + a handler.

In the template bind `[(first)]` / `[(rows)]` and take sort through `(onSort)`. Never bind `onLazyLoad` or
`[sortField]`; the latter re-sorts and emits `onSort` twice.

**A page list's `p-table` (the one with `[appTableState]`) takes `appViewportFit`** (`@core/ui`), so its
sideways scrollbar stays on the screen; wire it as `order-list` does. A table inside a drawer, a tab, a
widget or a section of a longer page opts out with `data-no-viewport-fit="why"` (lint wants one or the
other). It measures the page; never a fixed `calc(100vh - Nrem)`, which an open filter panel or a wrapped
row of chips breaks. A phone gets no box of its own.

**Every filtered list sits in `app-filter-panel`.** Its `[filterBar]` takes one server-side search box plus
the quick filters that stay in reach while the panel is folded. Read `backend.md` → **Search boxes** first.

**Lookup data has one owner.** Categories, stores, tenant settings, tenant users and category margins
load once per session via `LookupData` (`@core/data/lookup-data`); never add a second resource for
them.

- After a partial settings save, call `patchTenantSettings(patch)`. `refresh()` is for identity
  changes.
- Fetch users directly only for a **different** tenant than the session's, and only once that tenant
  is chosen.

## Cross-cutting services

**Never inject PrimeNG's `MessageService` / `ConfirmationService`.** Use `ToastHelper`,
`ConfirmDialogHelper` and `FileDownloadHelper` (`@core/ui`).

**Gate UI through `SessionStore`'s role and module methods.** There is no permission-string API; the
frontend mirrors the backend's role and module checks exactly. Hiding a control is honest UI, **never** a
security boundary; the endpoint's policy is.

**Plan modules.** `canUseModule(m)` restates the server's gate; the menu's behaviour is in
`docs/SUBSCRIPTION-BILLING-SYSTEM.md` → Frontend mirror and pinned by `menu-items.spec.ts`.

- **Routes are closed by default.** A counter route goes in its routes file's `Core` group: one
  empty-path parent behind `moduleGuard('Core')`, placed *after* the plan-free routes, because the
  guard redirects rather than declines.
- **Menu rows:** a row belongs to `Core` unless it or its group names another module or `null`.
- **Anything that loads at startup must ask `canUseModule` first** (as `LookupData` does), or a
  Marketplace-only tenant opens on a row of 403 toasts.

## i18n

Use `injectT()`: `t('products.title')` in a template, `this.t('key', { count: 5 })` in TypeScript.

## Mobile-first — not negotiable

**Design the 375 px layout first, then widen with `sm:` / `lg:` / `xl:`.** Building for a desk and
shrinking gives a phone screen a desktop's information architecture.

- **Every flow must be completable on a phone.** If a step needs a wide screen, the flow is wrong.
- **Wide content scrolls inside its own container**, never the page body. A `p-table` that pushes the
  page sideways is a bug.
- **The primary action stays reachable**: a sticky bar at the bottom of the viewport, not a footer
  that scrolls away.
- **Breakpoints reflect the container, not the viewport.** The open sidebar takes ~224 px, so
  `md:grid-cols-6` fires at 150 px columns. Measure the container (`transfer-list.html` records the
  numbers).
- **A label that won't fit gets `[iconOnly]` + `aria-label`**, never `hidden lg:inline`.
- **Verify at 375×667 with the Playwright MCP before calling it done.**

Reach for what exists: `NavigationStore.isMobile`, `mediaQuerySignal(BREAKPOINT.*)` (`@core/utils`),
`p-drawer` + `appScrollBlocker`.

**Never give a control a bigger `size` for mobile.** A phone keeps desktop control sizes.
`src/styles/touch.css` fixes only what a finger needs.

## Styling

**Read `docs/platform/DESIGN-SYSTEM.md` before writing UI.** It owns the colour vocabulary, button and
panel shapes, and the two error/empty-state shapes. Never invent a third, and don't restate its rules here.

**A PrimeNG component first; hand-built markup only as a fallback.** Cosmetic differences never
justify rejecting one, since `pt` carries classes onto inner elements. Tailwind v4 does layout around
the components. Colour comes from the design system's semantic names, never a raw palette class.

## API errors

The RFC 9457 body on `error.error` is `ApiProblem` (`@core/interceptors/error/http-utils`). `errors`
holds one array per field, keyed by camel-cased JSON path (`images[0].file`). If the type is wrong, fix the
OpenAPI document (`Api/Extensions/OpenApiExtensions.cs`); never re-declare the shape.

**The global interceptor is the default reporter**: a 400 that names fields is toasted, a 500 gets a
dialog. Never write error plumbing just to get a toast. A caller claims a failure with
**`suppressErrors()`** (`@core/interceptors`), never a hand-built `HttpContext`:

- **`'fields'`** silences only that toast (a 500 keeps its dialog). `submitToApi` sets it.
- **`'all'`** (the default) silences dialogs too, for an expected failure like the startup session
  probe's 401.

**A request whose failure the screen already shows** (an `<app-load-error>` with retry, a lookup where
"not found" is the answer) passes `suppressErrors()`, otherwise the user is told twice. Re-check it
whenever a template gains an `<app-load-error>`.

## Forms

Every form is **Signal Forms**: no `FormGroup` anywhere. References: `login` (page), `inventory-scan-list`
(filter), `product-form-dialog` (complex dialog).

**Import `SIGNAL_FORM` (`@shared/forms`), not the pieces.** It bundles `ResetOnDialogClose`, which
clears `touched` / `dirty` when the `p-dialog` closes. Imported separately, it gets forgotten, and
the dialog reopens showing "required" on blank inputs.

**Submit with `submitToApi`** (`@shared/forms`): it maps the error dictionary onto the fields, sets the
suppression token, and needs no try/catch. When the action needs the server's answer, use
**`submitForBody`**, which returns `{ failure } | { body }`. Never a `tap` writing into a `let`.

- **`<app-field-error>` on an input always takes `[label]`**, so the message names the field.
- **Every form ends with a root `<app-field-error [field]="form" />`.** A message matching no field
  lands there; one showing up means validator and form have drifted.
- **Gate `required` with `requiredWhenTouched`**, never a bare `required()`, which paints a freshly
  opened form red.
- **Bound a `p-inputnumber` with `atLeast` / `atMost`** (`@shared/forms`), never `min()` / `max()` or a
  template `[min]` / `[max]`.
  - PrimeNG clamps a typed figure to the bound on blur, so the form validates the moved number: a
    seller's 0 is saved as 0,01.
  - Only `[min]="0"` is safe (it keeps the minus sign out). The same holds for an `ngModel` box, which
    reports its refusal on the read side (see `pure-gold-rate`).
  - The cost: − / + buttons can step past the bound to a value the form then refuses.
- **Whatever runs after a successful submit** (navigation, session refresh) needs its own try/catch.
  `FormRoot.onSubmit` doesn't await `submit()`, so a rejection there is swallowed.

## Standalone controls

A control outside a form uses `ngModel`. PrimeNG exposes its value only through its CVA, so a
`form()` tree for one checkbox buys nothing.

- **Bind `[(ngModel)]="sig"`** (signal uncalled).
- **Split into `[ngModel]` + `(ngModelChange)` only for a real handler**: a server call, a persist, an
  optimistic write that reverts, or a value owned elsewhere (`ThemeManager.preference`). A bare
  `sig.set($event)` is not one.
- **In the split form, apply first and revert on failure.** Writing the old value back leaves the
  control showing the refused state (see `ai-studio-directions.ts`).

**Inside a `<form [formRoot]>` there is no `ngModel`.** `FormsModule`'s `NgForm` would answer the
same submit. A control that sits in the form but isn't saved (a period tab, an "add a row" picker) is
a Signal Form field: its own `form(signal)`, or a model member the submit leaves out (`sale-list`,
`card-commissions`). Its disabled state comes from the schema (`disabled(path, { when })`).
