---
paths:
  - "src/angular/**"
---

# Frontend Rules (Angular 22)

**Modernize on touch:** when you edit an existing Angular file, bring it to current Angular idiom
with the official migration schematics, **scoped to that file** via `--path`. Don't sweep unrelated files.

**Structure:** `core/` (singletons: auth, state, interceptors, i18n, layout; `core/api/` = NSwag
client) · `features/` (lazy-loaded) · `shared/` (reusable).
Path aliases: `@core/*`, `@features/*`, `@shared/*`, `@environments/*`.

## TableState

Every `p-table` with `[lazy]="true"` **must** use `TableState<TDto>` from `@core/ui`, provided in the
component. Never hand-roll pagination, sorting, or filter debouncing. Its `args` tuple is
`[pageNumber, pageSize, orderBy, searchTerm]` — **spread it last** so it lines up with the generated
NSwag signature. Full guide: `src/angular/src/app/core/ui/TABLE-STATE-USAGE.md`.

## CoreContext

Inject `CoreContext`, never the PrimeNG services directly: `core.session`, `core.busy`, `core.msg`
(toast — **not** `toast`), `core.error`, `core.confirm`, `core.can('perm')`, `core.canAny(...)`.
The helpers behind it absorb ExpressionChanged errors, type-to-confirm, and global modals.

## i18n

Transloco. Languages `en-US` (default), `tr-TR`, `de-DE`; files in
`src/angular/public/assets/i18n/{lang}.json`. Use `injectT()` — `t('products.title')` in a template,
`this.t('key', { count: 5 })` in TypeScript.

## Styling

> **Read `docs/DESIGN-SYSTEM.md` before writing UI.** Its error and empty states are a fixed
> standard — never invent an ad-hoc one.

PrimeNG for interactive components, Tailwind v4 for layout, spacing, and color.

## API errors

NSwag methods return Observables. Backend failures surface as `ApiException`; read the code via
`error.result.errors[0].code`. When you handle an error inline, set the `SUPPRESS_ERROR_TOAST`
`HttpContext` token so the global interceptor doesn't also toast it.
