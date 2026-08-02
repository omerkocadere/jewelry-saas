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

## Cross-cutting services

Never inject PrimeNG's `MessageService`/`ConfirmationService` directly — use `ToastHelper`/
`ConfirmDialogHelper`/`FileDownloadHelper` (`@core/ui`) instead; they absorb ExpressionChanged
errors, type-to-confirm, and global modals. There is no global loading indicator —
request-in-flight state isn't tracked anywhere.

Gate UI on **roles and plan modules** via `SessionStore` — `isTenantAdmin()`, `isAnyAdmin()`,
`canManageStore()`, `canEditProduct(storeId)`, `hasModule('Rfid')`. There is no permission-string
API; the backend authorizes by role and module, and the frontend mirrors exactly that.

## i18n

Transloco. Languages `en-US` (default), `tr-TR`, `de-DE`; files in
`src/angular/public/assets/i18n/{lang}.json`. Use `injectT()` — `t('products.title')` in a template,
`this.t('key', { count: 5 })` in TypeScript.

## Styling

> **Read `docs/DESIGN-SYSTEM.md` before writing UI.** It owns the colour vocabulary, the button and
> panel shapes, and the fixed error/empty states — never invent an ad-hoc one, and don't restate its
> rules here or in CLAUDE.md.

PrimeNG for interactive components, Tailwind v4 for layout and spacing. Colour comes from the design
system's nine semantic names, never from a raw palette class.

## API errors

NSwag methods return Observables. Backend failures surface as `ApiException`; read the code via
`error.result.errors[0].code`. When you handle an error inline, set the `SUPPRESS_ERROR_TOAST`
`HttpContext` token so the global interceptor doesn't also toast it.
