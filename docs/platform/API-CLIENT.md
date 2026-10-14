# Generated API Client — Reference

**Last Updated**: October 14, 2026
**Orval** 8.42.0 · **Angular** 22.2 · **TypeScript** 6.0 · **.NET** 10

The frontend talks to the backend through a client generated from the running API's OpenAPI
document. Nothing under `src/angular/src/app/core/api/` is hand-edited — it is overwritten on every
regeneration.

> **The NSwag migration is finished.** `api-client.ts` and every call site are gone, so
> `core/api/` holds nothing but Orval output and `clean: true` may wipe it on each run. There is one
> client, one shape, and no frozen file to work around.

---

## Flow

```
Backend OpenAPI document ──► Orval ──► core/api/{tag}/{tag}.service.ts  (HttpClient, all verbs)
(localhost:5122/openapi/v1.json)         core/api/models/*.ts            (DTOs, enums, params)
        (orval.config.ts)
```

---

## Configuration — `src/angular/orval.config.ts`

```ts
export default defineConfig({
  kuyumsmart: {
    input: { target: 'http://localhost:5122/openapi/v1.json' },
    output: {
      mode: 'tags-split',
      target: './src/app/core/api/api.ts',
      schemas: './src/app/core/api/models',
      client: 'angular',
      clean: true,
      formatter: 'prettier',
      override: {
        angular: { retrievalClient: 'httpClient' },
      },
    },
  },
});
```

| Setting           | Value        | Why                                                                                                                                                                     |
| ----------------- | ------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `mode`            | `tags-split` | One service per OpenAPI tag, one file each, so a lazy route only pulls in the operations it uses. The NSwag client was a single ~5900-line file every route had to load. |
| `client`          | `angular`    | Emits `@Injectable({ providedIn: 'root' })` services around `HttpClient`; methods return `Observable`.                                                                   |
| `retrievalClient` | `httpClient` | One shape per operation: a service method. The `httpResource` alternative is not emitted — see below.                                                                    |
| `clean`           | `true`       | Wipes the target folder each run. Safe — and necessary — now that everything in it is generated: a renamed or dropped OpenAPI tag would otherwise leave its stale service behind.      |

### Why no generated `httpResource`

Orval's `retrievalClient: 'both'` used to emit a second shape per GET — 19 files, 3,942 lines. Not
one was ever used, and the reason is structural: the generated request callback always returns a
request.

```ts
params: filterParams(params?.() ?? {}, new Set<string>([]))   // undefined → {} → the request still goes out
```

Angular only leaves a resource `idle` when that callback returns `undefined`
(`_resource-chunk.mjs`: `request === undefined ? 'idle' : …`), so a generated wrapper can never
skip a fetch. Every conditional read in this app needs exactly that — `TableState` before a tenant
resolves, the transfer badge without permission, a lookup before login. Orval has the concept
internally (`@orval/angular`: `supportsIdleGuard`) but applies it only to request **bodies**, never
to query params, and no config option exposes it (re-checked across all of `AngularOptions` —
`provideIn`, `retrievalClient` and its deprecated alias — on Orval 8.33.0). Re-checked on 8.42.0 by
generating `'both'`: the wrapper still builds `params?.() ?? {}`, and its `request` escape hatch is
typed to return a request, never `undefined`.

**Enums never carry `null`.** .NET leaves `null` among the values of some enums that are nullable
somewhere; Orval up to 8.33 ignored it, 8.42 reads it and types every field naming that enum as
`T | null` (5 compile errors, e.g. `Record<InvoiceStatus, string>`). `OpenApiExtensions.KeepNullOutOfEnums`
strips it; a nullable field still says `null` on the property (`oneOf`), pinned in `OpenApiContractTests`.

So there is one read idiom: `rxResource` over the service method.

---

## Generated structure

**35 tag folders** — 210 service methods, 386 model types plus a barrel.

| File                     | Contents                                                                                       |
| ------------------------ | ------------------------------------------------------------------------------------------------ |
| `{tag}/{tag}.service.ts` | `@Injectable({providedIn:'root'})` class — one method per operation, all verbs, `Observable<T>` |
| `models/*.ts`            | One file per DTO, enum, and `*Params` type, re-exported from `models/index.ts`                  |
| `index.ts`               | Barrel of every service. Orval writes it unasked; ESLint bans importing it (`no-restricted-imports`) |

```ts
import { ProductsService } from '@core/api/products/products.service';
import type { GetProductsParams, ProductDto } from '@core/api/models';
```

### Tag → service mapping

Every endpoint group derives from `EndpointGroupBase`, and
`WebApplicationExtensions.MapGroup()` applies `.WithTags(groupName)` automatically. Orval turns each
tag into one folder and one service class (`Products` → `products/products.service.ts` →
`ProductsService`). Adding a group needs no config change — derive from `EndpointGroupBase` and
regenerate.

---

## Reads vs commands

One shape each, applied everywhere — `TableState` included, so it is no longer an exception.

**Read** — `rxResource` over the service method:

```ts
private readonly products = rxResource({
  params: () => this.filters(),
  stream: ({ params }) => this.api.getProducts(params),
});
```

**Command** — `await lastValueFrom(this.api.createProduct(body))`. `resource` is read-only by
documentation (*"intended for _read_ operations, not operations which perform mutations"*) and
aborts in-flight requests when its injection context is destroyed, which would truncate a write.

**"Fetch nothing yet"** — return `undefined` from `params`:

```ts
params: () => (this.tenantId() ?? undefined),   // undefined ⇒ status 'idle', no request
```

Only `undefined` does this. `null` is a valid param value and the request goes out — a distinction
that has bitten this codebase before. Three anti-patterns to avoid inside `stream`:

| Written as       | What actually happens                                                        |
| ---------------- | ------------------------------------------------------------------------------ |
| `return of([])`  | Status becomes `resolved` and `hasValue()` is `true` for data never fetched   |
| `return EMPTY`   | Resource **errors** — *"Resource completed before producing a value"*         |
| reading a signal | `stream` runs untracked, so the resource never reacts to that signal changing |

---

## Base URL — interceptor, not an injection token

Generated calls use **relative** paths (`/api/Products`). There is no `API_BASE_URL` token in the
Orval client. `apiBaseUrlInterceptor` (first in the chain) prefixes `environment.apiUrl` onto any
URL starting with `/api/`:

```ts
export const apiBaseUrlInterceptor: HttpInterceptorFn = (req, next) =>
  next(req.url.startsWith('/api/') ? req.clone({ url: environment.apiUrl + req.url }) : req);
```

In production `apiUrl` is empty — the Angular build is served from the backend's own `wwwroot`, so
the interceptor is a no-op. In development it supplies the `localhost:5122` origin. It is scoped to
`/api/` so Transloco's `assets/i18n/*.json` requests are left alone.

The interceptor is the only base-URL mechanism left. `API_BASE_URL` was an NSwag injection token and
went out of `app.config.ts` with `api-client.ts`.

---

## Generated shapes

**Query/route params are one object per operation**, PascalCase, matching the backend query model:

```ts
export type GetProductsParams = {
  ProductCode?: string;
  CategoryId?: number;
  SoldAfter?: string;
  PageNumber?: number;
  PageSize?: number;
  OrderBy?: string;
  SearchTerm?: string;
  // …
};

this.products.getProducts({ PageNumber: 1, PageSize: 20, CategoryId: 3 });
```

Annotating the object with its `Get*Params` type is what type-checks every key against the
contract — a renamed backend field becomes a compile error instead of a silently dropped filter.

**DTOs are interfaces**, nullable fields as `?: T | null`, dates as ISO `string` (use `DatePipe`
directly). Unlike the NSwag output there is **no `[key: string]: any` index signature**, so typos in
property names are caught.

**Enums are a const object plus a matching type** — usable as a value, unlike NSwag's bare string
literal union:

```ts
export type Karat = (typeof Karat)[keyof typeof Karat];
export const Karat = { '8K': '8K', '14K': '14K', NUMBER_925: '925' /* … */ } as const;
```

**`null` and `undefined` params never reach the wire.** Every generated method runs its params
through `filterParams`, which drops both before building `HttpParams`. Clearing a filter removes the
key from the query string rather than sending an empty value.

---

## Regeneration

Two terminals — running the generator in the same terminal as `dotnet run` kills the backend.

```powershell
# Terminal 1 — wait for "Now listening on: http://localhost:5122"
cd src/backend/Api && dotnet run

# Terminal 2
cd src/angular && npm run api
```

Rules:

1. The backend must be listening — Orval reads the live OpenAPI document. Orval performs the
   `clean: true` wipe **before** it fetches that document, so a run against a stopped backend would
   empty `core/api/` and then fail. The `preapi` hook (`scripts/require-backend.mjs`) probes
   `localhost:5122/openapi/v1.json` first and aborts the run instead.
2. Regenerate yourself after any backend contract change; never ask the user to.
3. Nothing under `core/api/` is ever hand-edited.

---

## Binary downloads

**Declare exactly one content type.** A file endpoint needs two things to generate as a blob:

- `.Produces<Stream>(...)` — not `byte[]`, which .NET describes as a base64 JSON string.
- **one** content type. Orval decides the response type from the binary schema, but a second
  declared type sends it down an Accept-header overload branch that never looks at that schema and
  falls back to `string`.

`ExportTransferRequest` and `DownloadAsset` always had one and generate correctly. `ExportProducts`
declared both xlsx and csv, generated as `Observable<string>`, and its caller had to bypass the
client with a hand-built `HttpClient.get(..., { responseType: 'blob' })`. It now declares
`application/octet-stream` — the concrete type is chosen at runtime from the `Format` query param —
and the call site uses the generated method.

A previous version of this file blamed the `xml` substring in the xlsx mime. That was wrong:
`ExportTransferRequest` returns the same mime and was never affected.

---

## Migration status

| Stage    | Scope                                                                                    | State       |
| -------- | ---------------------------------------------------------------------------------------- | ----------- |
| Aşama A  | `core/` + `shared/` on Orval; `apiBaseUrlInterceptor`; `npm run api`                     | done        |
| Aşama B  | `features/` — all 20 remaining call sites moved over                                     | done        |
| Aşama C  | NSwag's infrastructure removed: `nswag.json`, `NSWAG-SETUP.md`, the dotnet-tools manifest, `npm run nswag`, `NSWAG-CLIENT.md`, and the OpenAPI transformers that only existed to work around it | done |
| Aşama C+ | `api-client.ts` (12,764 lines) deleted; `API_BASE_URL` provider dropped; `clean: true`   | done        |
| Single read idiom | `retrievalClient` → `httpClient` (19 unused `.resource.ts` deleted); the 12 reads that faked "don't fetch" with `of([])`/`EMPTY` moved to `params → undefined` | done |
