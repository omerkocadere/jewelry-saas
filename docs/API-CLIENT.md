# Generated API Client — Reference

**Last Updated**: August 3, 2026
**Orval** 8.23.0 · **Angular** 22.1 · **TypeScript** 6.0 · **.NET** 10

The frontend talks to the backend through a client generated from the running API's OpenAPI
document. Nothing under `src/angular/src/app/core/api/` is hand-edited — it is overwritten on every
regeneration.

> **`api-client.ts` is frozen.** The old NSwag output is still on disk for the `features/` files not
> yet moved, but the generator is gone — its config, its dotnet tool, its npm script and its docs were
> all deleted, so that file can no longer be regenerated. It is deleted along with its last call
> sites. **Write new code against Orval only, and never hand-patch `api-client.ts` to follow a
> contract change — move the call site instead.**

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
      clean: false,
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
| `clean`           | `false`      | `clean` wipes the target folder, and the frozen `api-client.ts` still lives there. Turned on the day that file goes, so stale generated files can no longer linger.      |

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
to query params, and no config option exposes it (checked across all of `AngularOptions`, Orval
8.23.0).

So there is one read idiom: `rxResource` over the service method.

---

## Generated structure

**21 tag folders** — 131 service methods, 194 model types plus a barrel.

| File                     | Contents                                                                                       |
| ------------------------ | ------------------------------------------------------------------------------------------------ |
| `{tag}/{tag}.service.ts` | `@Injectable({providedIn:'root'})` class — one method per operation, all verbs, `Observable<T>` |
| `models/*.ts`            | One file per DTO, enum, and `*Params` type, re-exported from `models/index.ts`                  |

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

`API_BASE_URL` is still provided in `app.config.ts` because the frozen `api-client.ts` injects it; it
goes away with that file.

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

1. The backend must be listening — Orval reads the live OpenAPI document.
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
| Aşama B  | `features/` — the 9 `TableState` components and `tenant-settings` are done; 41 files still on `api-client.ts` | in progress |
| Aşama C  | NSwag's infrastructure removed: `nswag.json`, `NSWAG-SETUP.md`, the dotnet-tools manifest, `npm run nswag`, `NSWAG-CLIENT.md`, and the two OpenAPI transformers written only for it (`InlineBinaryFormProperties`, `PruneNullFromEnumSchemas`) | done |
| Aşama C+ | Delete `api-client.ts` itself with its last call sites; drop the `API_BASE_URL` provider; set `clean: true` | pending |
| Single read idiom | `retrievalClient` → `httpClient` (19 unused `.resource.ts` deleted); the 12 reads that faked "don't fetch" with `of([])`/`EMPTY` moved to `params → undefined` | done |
