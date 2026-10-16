---
paths:
  - "src/angular/**"
---

# Frontend Rules (Angular 22)

Only what the Angular/PrimeNG docs can't tell you. Generic framework behaviour belongs in the docs,
not here — check `#primeng` and the `angular-developer` skill for that.

**Modernize on touch:** bring an edited file to current idiom with the official migration schematics,
**scoped to that file** via `--path`. Don't sweep unrelated files.

**Structure:** `core/` (singletons: auth, state, interceptors, i18n, layout; `core/api/` = generated
client) · `features/` (lazy) · `shared/` (reusable).
Aliases: `@core/*`, `@features/*`, `@shared/*`, `@environments/*`.

**`shared/` is earned — count the consumers.** Two or more features (or `core/layout`) → `shared/`;
one feature → that feature's folder, at its consumers' nearest common ancestor; only `core/` →
`core/`. **Generic UI** — a component with no domain in it (a dialog shell, a metric tile, an empty
state) — lives in `shared/ui/` and is imported through the `@shared/ui` barrel, never by file path.
**A domain's reusable pieces** live with that domain in `shared/{domain}/` (`valuables`, `counterparties`,
`pricing`) and are imported by file or through that domain's own barrel, never through `@shared/ui`:
`app.ts` imports that barrel eagerly, so a palette or a counterparty picker in it would ship on every cold
page load (landmine 1 below).

## Barrels — two landmines, neither caught by `tsc`, lint, or a green build

**1. Never import a barrel from a lazy `*.routes.ts`.** The bundler hoists its whole closure into the
initial chunk: one `import { canManageStoreGuard } from '@core/auth'` took `main` from **96.9 kB to
548.6 kB**. Import the guard's own file. Same for eager consumers — `app.ts` imports `@shared/ui`, so
whatever that barrel re-exports lands on every cold page load; fix it in the re-exported module (as
`ChartCard` does, loading ApexCharts behind a dynamic `import()`), not in the export list. Only the
chunk table ever shows the regression.

**2. Never delete a barrel export on the strength of a `tsc` pass.** A component array reached through
`@shared/…` (`SIGNAL_FORM`) binds that alias as the owning module of every member, so each must stay
exported or the production build fails with **NG3004**.

## Generated API client

Import services from `@core/api/{tag}/{tag}.service`, types from `@core/api/models`; every operation
takes one params object — `getProducts({ PageNumber: 1, PageSize: 20 })`. Orval also writes a root
`@core/api` barrel of every service; ESLint rejects importing it.

**Reads vs commands — one shape each.**

- **Read** → `rxResource({ params, stream })`.
- **Command** → `await lastValueFrom(...)`, never a resource: a resource aborts its in-flight load when
  its injection context dies, so a dialog closing mid-save would cancel the write with the server state
  unknown.
- **A re-read that finishes a command** — the row a parent must be handed once the write has landed —
  is awaited with it, `lastValueFrom` too, for the same reason: a resource's `reload()` dies with its
  params, so a drawer closed meanwhile would never tell the list. `ikas-order-drawer` is the reference.
  What a screen shows is still a resource — the re-read hands its value back to one (`.set`).
- **"Fetch nothing yet"** → return `undefined` from `params`, and only that — `null` is a valid param
  value, so the request goes out. Never fake it inside `stream`: `of([])` reports `resolved` for data
  never fetched, `EMPTY` errors outright.

Orval emits **no** `httpResource` wrappers: its request callback always returns a request, so it can
never go idle. Details in `docs/platform/API-CLIENT.md`.

**Reading a resource's value — `valueOr`, never `value() ?? x`.** `resource.value()` **throws**
(`ResourceValueError`) while the resource is in an error state, so a `??` or `?.` after it is dead
code — and the throw lands in change detection, blanking the whole view rather than one cell. A
`defaultValue` does not save it; only `hasValue()` and `snapshot()` are safe reads. Use
`valueOr(resource, fallback)` (`@core/utils/resource-value`), and **hoist it to a field** — it builds
a computed, so calling it inside another computed rebuilds one per evaluation. An ESLint rule
(`no-restricted-syntax` in `eslint.config.js`) fails the build on both broken shapes; Signal Forms'
own `.value()` does not match it. A value that must stay on screen while its next request is out —
rows, counts beside a picker — is `heldValue(resource)` from the same file, never a hand-rolled
`linkedSignal`: a params change drops the resource's value for the whole request.

## TableState

Every `p-table` with `[lazy]="true"` **must** use `TableState<TDto>` from `@core/ui`, provided in the
component — never hand-roll pagination, sorting or filter debouncing. Full API on the class itself.
Annotate the `params` return type; that is what type-checks every key against the generated contract:

```ts
// The Signal Forms model *is* the criteria — `connectSource` takes a plain Signal, no bridge.
private static defaults() { return { categoryId: null as number | null }; }
private readonly criteria = signal(ProductList.defaults());
protected readonly filterForm = form(this.criteria);           // a filter form has no validators

this.table.connectSource({
  criteria: this.criteria,
  clear: () => this.criteria.set(ProductList.defaults()),
  params: (f, page): GetProductsParams => ({ ...page, CategoryId: f.categoryId }),
  fetch: (params) => this.products.getProducts(params),
});
```

- `defaults()` is a **factory, not a constant** — `clear` hands its result straight to the model, so a
  shared object would let one screen's cleared arrays alias the next one's.
- Any signal read inside `params` needs no manual `reload()` **and no page reset** — `first` is linked
  to the whole query. A signal kept *outside* `params` still needs its own `reload()`.
- `clear` restores the **defaults**, not empty.
- Two filter fields that must move together (tenant → user) go in **one model write** — two writes mean
  two debounced requests. Bind that control with `(valueChange)`, not `[formField]`.
- **A period picker is the list's tab, not a filter.** Keep it out of `criteria` and read it in
  `params`: a tap asks at once instead of after the debounce, `clear` leaves it, and the badge does not
  count it (`ikas-orders` is the reference).
- **Something beside the table that asks the same question** — counts per period, a summary — reads
  `appliedCriteria`: the filters the last request applied, debounced, a short search held back.

**Every filtered list sits in `app-filter-panel`**, and the lists are moving onto its `[filterBar]`:
one search box, plus the quick filters that must stay in reach while the panel is folded. That box is
answered by the server across several columns — read `backend.md` → **Search boxes** before moving a
list onto it.

Template: bind `[(first)]`/`[(rows)]` and let PrimeNG write paging back; sort comes through `(onSort)`.
Do not bind `onLazyLoad`, and do not bind `[sortField]` — that makes PrimeNG re-sort and emit `onSort`
twice.

```html
<p-table [appTableState]="table" [value]="table.items()" [lazy]="true" [paginator]="true"
         [(first)]="table.first" [(rows)]="table.pageSize"
         [totalRecords]="table.totalCount()" [loading]="table.status() === 'loading'"
         (onSort)="table.onSort($event)">
```

**Lookup data has one owner.** Categories, stores, tenant settings, tenant users and category margins
load once per session via `LookupData` (`@core/data/lookup-data`) — never add a second resource for the
same endpoint. After a partial settings save call `patchTenantSettings(patch)` rather than refetching;
`refresh()` is for identity changes. A screen fetches users itself only for a **different** tenant than
the session's, and only once that tenant is chosen.

## Cross-cutting services

Never inject PrimeNG's `MessageService`/`ConfirmationService` directly — use `ToastHelper`/
`ConfirmDialogHelper`/`FileDownloadHelper` (`@core/ui`); they absorb ExpressionChanged errors,
type-to-confirm, and global modals. There is no global loading indicator.

Gate UI on **roles and plan modules** via `SessionStore` — `isTenantAdmin()`, `isAnyAdmin()`,
`canManageStore()`, `isSuperAdmin()`, `canEditProduct(storeId)`, `canUseModule('Core')`. There is no
permission-string API; the backend authorizes by role and module and the frontend mirrors exactly that.

**Plan modules on the client.** `canUseModule(m)` is the server's module gate restated — always true
for a SuperAdmin, otherwise the profile's `enabledModules` must include `m` (the plan's, a VIP's
too — the server decides, the client never re-derives it) — and `landingPath` is where a session starts
(`/home` with `Core`, `/marketplace/ikas` with only `Marketplace`). Like the backend's endpoint groups,
both are **closed by default**: a counter route goes inside its routes file's `Core` group (one empty-path
parent behind `moduleGuard('Core')`, placed after the plan-free routes, since the guard redirects rather
than declines), and a menu row belongs to `Core` unless it or its group names another module or `null` —
locked on a plan without it. A plan that holds `Core` sees the other module's rows locked, still visible (a
heading whose rows are all locked is drawn as that one locked row); a plan without `Core` sees only its own
rows — nothing locked, no heading over nothing, no empty section. **Anything that loads at
startup must ask `canUseModule` first** — `LookupData`, the transfer badge and the credit wallet do —
or a Marketplace-only shop opens every session on a row of 403 toasts.
Hiding a control is an honest UI, **never** a security boundary — the endpoint's policy is.

## i18n

Transloco. `en-US` (default), `tr-TR`, `de-DE`; files in `public/assets/i18n/{lang}.json`. Use
`injectT()` — `t('products.title')` in a template, `this.t('key', { count: 5 })` in TypeScript.

## Mobile-first — not negotiable

> **The jeweler is standing at the counter holding a phone.** Sales, collections, drawer counts and
> transfers are done on it, with a customer waiting. A screen that only works on a desk is a screen
> that does not work.

**Design the 375 px layout first, then widen.** Write the phone template, get the flow complete on
it, and add `sm:` / `lg:` / `xl:` to open it up. The reverse — building for a desk and adding
breakpoints to shrink it — produces a phone screen with a desktop's information architecture:
horizontal tables, filter rows nobody can reach, a submit button below the fold.

What that means concretely:

- **Every flow must be completable on a phone.** If a step needs a wide screen, the flow is wrong,
  not the phone.
- **Wide content scrolls inside its own container**, never the page body. A `p-table` that forces the
  page sideways is a bug.
- **The primary action stays reachable** — a sticky bar at the bottom of the viewport, not a footer
  that scrolls away under a long form or basket.
- **Breakpoints reflect the container, not the viewport.** The open sidebar takes ~224 px off the
  content box, so `md:grid-cols-6` fires while the columns are still 150 px wide. Measure the
  container; `transfer-list.html` records the numbers that made this rule.
- **A label that will not fit gets `[iconOnly]` plus an `aria-label`**, never `hidden lg:inline`.
- **Verify at 375×667 before saying it's done**, with the Playwright MCP if it is a real screen.
  "Looks fine on my monitor" is not verification.

Reach for what already exists — `NavigationStore.isMobile`, `mediaQuerySignal(BREAKPOINT.*)`
(`@core/utils`), `p-drawer` + `appScrollBlocker`. **Control sizing is not your job:** a phone keeps
the desktop's control sizes, which is the ChatGPT/Claude scale. Never hand a control a bigger `size`
for mobile. `src/styles/touch.css` only fixes what a finger needs and the eye cannot see; see
`docs/platform/DESIGN-SYSTEM.md`.

## Styling

> **Read `docs/platform/DESIGN-SYSTEM.md` before writing UI.** It owns the colour vocabulary, the button and
> panel shapes, and the two error/empty-state shapes — pick one, never invent a third, and don't
> restate its rules here or in CLAUDE.md.

**A PrimeNG component first, hand-built markup only as a fallback.** Cosmetic differences never justify
rejecting one, and `pt` carries classes onto its inner elements. Tailwind v4 handles layout around the
components; colour comes from the design system's fifteen semantic names, never a raw palette class.

## API errors

The RFC 9457 body on `error.error` is typed `ApiProblem` (`@core/interceptors/error/http-utils`) — an
alias for the generated `HttpValidationProblemDetails`, nothing hand-declared. Every member is optional,
so one type covers a validator failure, a domain error and an empty body alike. `errors` holds **one
array per field**, keyed by JSON path (`images[0].file`), camel-cased per segment. When the type is
wrong, fix the OpenAPI document — never re-declare the shape here; `Api/Extensions/OpenApiExtensions.cs`
owns it.

**A 400 that names fields is toasted**, flattened into one line, unless the caller claims it via
**`suppressErrors()`** (`@core/interceptors`) — never a hand-built `HttpContext`. One scale, not two
booleans: **`'fields'`** silences that toast alone (a 500 keeps its dialog) and is what `submitToApi`
sets; **`'all'`** — the helper's default — silences dialogs too, for a call whose failure is an
expected answer like the startup session probe's 401.

**Who claims a failure is a rule, not a taste.** The global interceptor is the default reporter —
never write error plumbing just to get a toast. But a request whose failure the screen already shows
(an `<app-load-error>` with its retry, a lookup where "not found" is the answer) passes
`suppressErrors()` on the call, or one failure hits the user twice: panel plus toast. A second
resource on the same screen with no inline error state passes nothing — the toast is its only
report. This omission slipped through review four times; re-check it whenever a template gains an
`<app-load-error>`.

## Forms

Every form is on **Signal Forms** — no `FormGroup` anywhere, and the reactive-forms helpers are
deleted. References: `login` / `register` / `user-profile` (pages), `inventory-scan-list` (filter),
`product-form-dialog` (complex dialog).

**Import `SIGNAL_FORM` (`@shared/forms`), not the pieces** — `[FormRoot, FormField, FieldError,
ResetOnDialogClose]`. The last is why it is a bundle: it clears `touched`/`dirty` when the surrounding
`p-dialog` closes, and imported separately it gets forgotten, so the dialog reopens showing "required"
on blank inputs with no error and no clue.

In a submit action use `submitToApi` (`@shared/forms`): it maps the error dictionary onto the fields,
sets the suppression token itself, and needs no try/catch. It takes a factory because the token has to
go on the request as it is built:

```ts
const failure = await submitToApi(field, (o) => this.stores.createStore(command, o));
```

When the action needs what the server answered — the new row's id to navigate to, the saved settings
to show — use `submitForBody`, which hands back `{ failure } | { body }`; never a `tap` writing the
body to a `let` on its way past:

```ts
const sent = await submitForBody(field, (o) => this.scans.startQrScan(command, o));
if (sent.failure) return sent.failure;
await this.router.navigate(['/inventory/qr-scan', sent.body]);
```

- **`<app-field-error>` on an input always takes `[label]`** — the message names the field, which is
  what tells the user which of three red boxes to fix. Leave it off only on the form root.
- **Every form ends with a root `<app-field-error [field]="form" />`.** A message matching no field
  lands there and is otherwise invisible. Expected on the Identity endpoints; anywhere else it means
  validator and form have drifted.
- **Gate `required` on `touched` — `requiredWhenTouched` (`@shared/forms`), never a bare `required()`**,
  which paints every empty box red on a form the user has only just opened. The why is in its docblock.
- **A bound on a `p-inputnumber` bound with `[formField]` is `atLeast` / `atMost` (`@shared/forms`),
  never `min()` / `max()`.** Signal Forms hands those bounds to the control, and PrimeNG's InputNumber
  then moves a typed figure to the bound on blur or Enter and the form validates the moved figure —
  the seller's 0 is saved as 0,01. A template `[min]` / `[max]` on that box is the same clamp by
  another door: only `[min]="0"` stays, which keeps the minus sign out and moves nothing. An `ngModel`
  box is under the same rule — no `[min]` / `[max]` but `[min]="0"` — and says its refusal on the read
  side, as the till's outage rate box does (`pure-gold-rate`). The cost: a box with − / + buttons
  steps past its bound to a figure the form then refuses, because PrimeNG has one bound for both.
- Whatever runs **after** a successful submit — a navigation, a session refresh — needs its own
  try/catch: `FormRoot.onSubmit` calls `submit()` without awaiting or catching, so a rejection there is
  swallowed and the user is left on a re-enabled form with no message.

## Standalone controls

A control outside a form uses `ngModel` — PrimeNG exposes its value only through its CVA, so a `form()`
tree for one checkbox buys nothing. Bind it `[(ngModel)]="sig"` (signal uncalled). Split into
`[ngModel]` + `(ngModelChange)` **only** when the write needs a handler — a server call, a persist, an
optimistic write that reverts, or a value owned elsewhere (`ThemeManager.preference` is `asReadonly()`).
A bare `sig.set($event)` is not a handler.

In the split form, apply the change first and revert on failure: writing the old value back leaves the
control showing the state the server refused, because `ngModel` only reacts to a value that changed
(see `ai-studio-directions.ts`).

**Inside a `<form [formRoot]>` there is no `ngModel`.** `FormsModule` puts its own `NgForm` on that same
element, and the two then answer one submit (`ngNoForm` and `[ngModelOptions]="{ standalone: true }"`
only quiet it). A control that sits in the form but is not saved — a list's period tab, a sheet's "add a
row" picker — is a Signal Form field like the rest: its own `form(signal)`, or a member of the model
that the submit leaves out (`sale-list`, `card-commissions`). Its disabled state is the schema's
(`disabled(path, { when })`), since `[formField]` binds the attribute itself.
