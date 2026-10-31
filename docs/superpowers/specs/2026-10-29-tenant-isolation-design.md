# Tenant isolation, the duplicate rule, and the index audit

Date: 2026-10-29. Issues #261 (tenant filter) and #239 (index audit), and the PROD incident that came with PR #263.
Branch: `feat/order-tracking`, in the shared working tree (the user, 2026-10-29). PR #263 was merged to `main` on
2026-10-29 at 08:31 UTC. Every commit of this work starts with `🛡️` (§12).
Mandate: the user appointed the author chief engineer and architect. The design is what current Microsoft guidance
recommends, with no compatibility layer for old shapes and no patch in place of a root fix.

## 1. Why

**The incident (PROD, 2026-10-29).** After the 06:13 UTC deploy, the "Mükerrer" count took 11–30 s per call, and
some calls ended in a SQL timeout and HTTP 500. The count is a background request every tab sends on every order
change. The cause, from Query Store:

| | |
|---|---|
| Query | `OrderDuplicates.FlaggedIdsAsync` (query 53143) |
| Bad plan | plan 1991, compiled for tenant 1 (Goldman, 9 orders) by the first caller after the deploy |
| Cost of the bad plan for Eli Star (tenant 6, 1,481 orders) | 272 runs in two hours, average 13.3 s, 5.17 M logical reads, 11.3 s CPU each |
| Cost of a plan compiled for tenant 6 | 13 ms, 298 reads |

**The two roots behind it.**
1. **The tenant filter `(@p = 1 OR TenantId = @t)`.** It keeps SQL Server from seeking any `TenantId`-leading index.
   It also makes every cached plan a guess about one tenant's size. Measured on PROD over 30 days:
   - `IX_TrackedOrders_TenantId_OrderedAt` was read 1,944 times, all scans, no seek.
   - Parameter Sensitive Plan optimization is on (compatibility 160) but produced 0 query variants: it works only
     on equality predicates.
2. **The duplicate rule is a self-join whose best plan depends on the tenant's size.** On a 50-tenant, 300,626-order
   copy (§3), today's SQL ran for one 60,000-order tenant:
   - 0.3 s when the big tenant compiled the plan first;
   - 62 s, or more than 90 s, when a smaller tenant compiled it first.

**What a naive #261 fix would break.** The recon (`recon-261.md`, verified in the source) found two outages that
issue #261 does not mention:
1. **Every tenant user would be signed out within 3 minutes.** The cookie re-check (`SessionVersionStampValidator`)
   looks the user up before `HttpContext.User` is set. Under a fail-closed filter it would find nothing.
2. **A tenant would be locked out until midnight UTC.** `CachedSubscriptionStatusService` reads the subscription
   through the filter. Called by a job without a tenant, it would cache "Inactive" under the key the middleware reads.

In addition:
- 19 of the 23 `IOpenToSuperAdmin` requests rely on "no tenant means every tenant".
- `GetAllTenants` would return a 500.
- Impersonation start would fail.
- The module-in-use, seat-count and last-admin guards would read 0.

**#239.** The index count grew: PROD has 229 non-clustered indexes; the model snapshot has 226 (169 non-unique).
- 132 of PROD's indexes were read by no Query Store plan in 30 days.
- The convention that adds automatic indexes duplicates a primary key (`IX_AiStudioInspirationFavorites_TenantId`).
- It also adds a lone `IsDeleted` index to every soft-deletable table.

## 2. Sources (Microsoft Learn)

- **EF Core, Multi-tenancy:** a tenant column plus a global query filter; the filter reads a scoped tenant service.
- **Azure Architecture Center, Multitenancy and Azure SQL Database, shared multitenant database:**
  - store a tenant identifier in every tenant-owned table;
  - propagate the authenticated user and tenant identity into the database for every request;
  - re-establish that context whenever a pooled connection is reused;
  - use row-level security as a database-enforced safeguard against cross-tenant access.
- **SQL Server, Row-level security:**
  - the middle-tier pattern sets `SESSION_CONTEXT` after opening a connection, with `@read_only = 1`;
  - filter predicates and `AFTER INSERT` / `AFTER UPDATE` block predicates;
  - policies apply to `dbo` and `db_owner` too;
  - `ALTER ANY SECURITY POLICY` belongs to a privileged user only;
  - keep RLS objects in their own schema;
  - predicates stay simple, with no joins.
- **SQL Server editions 2022:** RLS and Parameter Sensitive Plan optimization are in Standard.
- **SESSION_CONTEXT, known issue:** in a parallel plan, on a session reset for reuse, it can raise access violations
  or return wrong results. The workaround is trace flag 11042 (SQL Server 2019 CU14 and later; PROD is 2022 CU27).
- **sp_set_session_context:** `@read_only` holds until the logical connection is reset. It can't be read-only under
  MARS. Our connection strings have no MARS and use default pooling.
- **Parameter Sensitive Plan optimization:** works on equality predicates only.
- **EF Core 10:** named query filters (`IgnoreQueryFilters([name])`), and `DbConnectionInterceptor.ConnectionOpened`.

## 3. Evidence

**Spike.** A throwaway Docker SQL Server 2022, compatibility 160, with the Enterprise-only adaptive features off.
- 50 tenants (9, 1,500 and 60,000 orders, the rest mixed); 300,626 orders and 327,932 pieces.
- Shaped after PROD's Eli Star: 96 % one-order customers, 1.09 pieces per order.
- Scripts in the session scratchpad (`spike/`); not committed.

Every candidate below returned exactly today's flagged set (tenant 1,500: 20; tenant 60,000: 1,512). Figures are for the
60,000-order tenant, worst compile order:

| Duplicate-rule candidate | Today's filter | `TenantId = @t` |
|---|---|---|
| Today's SQL | > 90 s (timeout) | 333,063 reads, 1.3 s |
| Today's SQL + `OPTION (RECOMPILE)` | 18,814 reads, 0.3 s | 18,814 reads, 0.35 s |
| Repeat customers only, rule in SQL | > 90 s | 35,250 reads, 0.19 s |
| One pass with `LAG`/`LEAD` | 398,528 reads, 0.7 s | 158,150 reads, 0.6 s |
| **Repeat customers' rows, rule in C#** | > 90 s | **15,197 reads, 0.11 s** (Eli Star size: 312 reads, 2 ms) |

RLS on the spike (filter predicates on orders and pieces, plus the app's `TenantId = @t`):

| Predicate | Order list page | Duplicate rows, small-first / big-first | Leak test |
|---|---|---|---|
| None | 78 reads | 15,197 / 1,912 | — |
| `TenantId = SESSION_CONTEXT('TenantId')` | 79 | **194,517** / 1,912 (reproducible) | 0 rows |
| `… OR SESSION_CONTEXT('Platform') = 1` | 78 | 15,197 / 1,912 | 0 rows |

- The leak test: the session says tenant 6, the query asks for tenant 7, and 0 rows come back.
- A session with no tenant and Platform = 0 sees 0 rows; Platform = 1 sees all.

**PROD, read-only.** Both PROD and test connect as `db_owner` (`KuyumSmartAdmin`, `KuyumSmartTestAdmin`), which holds
`ALTER ANY SECURITY POLICY`. Query Store keeps 30 days (oldest interval 2026-09-27) with capture mode AUTO, so a
cheap, rare query may be missing. `sys.dm_db_index_usage_stats` is denied to the app login.

## 4. Goals

1. **One enforced boundary now, a second one ready.** A tenant's rows are readable and writable only in that tenant's
   scope, enforced by the EF filter and the data scope. SQL Server RLS, the second, independent layer, is designed
   and measured but deferred (§8.2).
2. **Fail closed.** No scope means no rows. Reach across tenants is explicit and named, and exists only for SuperAdmin
   requests and system work.
3. **Plain equality.** Every tenant predicate is a plain equality, so every `TenantId`-leading index can seek.
4. **Bounded duplicate rule.** It reads the asked tenant's repeat customers, whichever tenant compiled the plan: at most
   2× the reads of a plan compiled for the tenant itself.
5. **Fewer counts.** The duplicate count runs only on an event that can change it.
6. **Index set.** The automatic-index convention stops adding redundant indexes. Each dropped index has all the
   evidence of §9.5 behind it. The usage check is a committed tool that can be run again.
7. **Nothing on screen changes but speed.** The badge's number and the list it opens stay equal.

## 5. Non-goals

- Database-per-tenant or sharding. Microsoft: prefer the simplest model that meets the needs; shared is right at this
  density.
- A PostgreSQL abstraction.
- Building RLS in this round (§8.2).
- Changing what counts as a duplicate.
- Sharing the count across a browser's tabs. Once events are filtered, the measured cost is about 2 ms per count at
  Eli Star's size.
- Performance isolation between tenants (noisy neighbour).
- Behaviour changes found by the recon that are not about isolation. Both stay as they are:
  - the AI render reading a soft-deleted source asset;
  - the dead Identity API routes, unless the check in §8.4 shows no caller.

## 6. Anti-goals (any of these makes the work a failure even if tests pass)

- A plan guide, plan forcing, `RECOMPILE`, `OPTIMIZE FOR`, or a new `FORCESEEK` used as the fix.
- An `OR` in the EF tenant filter, or any "no tenant means every tenant" rule left anywhere.
- An unnamed `IgnoreQueryFilters()` in production code.
- A count that disagrees with the list it opens.
- A compatibility shim, or a feature flag for the old filter.

## 7. The data scope: whose rows a unit of work may touch

One value answers it for the whole stack: **`DataScope` = `None` | `Tenant(id)` | `Platform`**. It is held by a scoped
service that is set once, then fixed: a second, different value throws, and reading it before it is set
throws. A read that threw acted on nothing, so the scope can still be set after one.

| Unit of work | Scope |
|---|---|
| Request of a user with a tenant claim (impersonation included: the claims are the target's) | `Tenant(tenant)` |
| Request of a SuperAdmin without a tenant | `Platform` (only `IOpenToSuperAdmin` requests get past `TenantValidationBehaviour`, as today) |
| Anonymous request | `None`. Its single lookup that must cross tenants (scan by short code, product image, login) runs through a named platform service (§8.4) |
| Hangfire job or `BackgroundService` | Starts in `None`. Platform-wide dispatch runs in `Platform`; per-tenant work runs in `Tenant(id)` |
| Cookie re-check, login | Explicit, §8.4 |
| Startup seeder, migration data steps | `Platform` |

- **Child scopes.** Background work gets its scope through one runner, `InTenantAsync(tenantId, work)` /
  `InPlatformAsync(work)`. Each call opens a child DI scope, so its own `DbContext` and connections carry that scope.
- **Per-tenant jobs.** The "ignore the filter, write `TenantId` by hand" pattern disappears from them. The recon counts
  33 named plus 13 unnamed uses in background code.
- **`ICurrentUser` stays for authorization (who is asking). `DataScope` is for data (whose rows).**
  `TenantValidationBehaviour` keeps its rules.

## 8. Enforcement

### 8.1 EF filter (`QueryFilterConventions`)

- **`ITenantEntity`:** `e.TenantId == scope.TenantId`. A null `TenantId` matches nothing. The SQL is `TenantId = @t`,
  with no `OR`.
- **`ApplicationUser` (`IMayBelongToTenant`):** the same comparison. EF's null semantics turn a null `TenantId` into
  `TenantId IS NULL`, which selects the platform users. Only the platform code paths of §8.4 run where that applies.
- **Across tenants:** `AcrossTenants()`, a named `IgnoreQueryFilters([QueryFilters.Tenant])` that throws unless the scope
  is `Platform`. It is the only cross-tenant read. A platform read for one named tenant is `AcrossTenants()` plus an
  explicit `Where`.
- **Unnamed ignores:** every one of the 21 unnamed `IgnoreQueryFilters()` becomes named (recon §3.2):
  - `[Tenant]` where it already behaved that way;
  - `WithDeleted()` where soft-deleted rows are wanted, as in `AiStudioJobRunner`'s asset reads;
  - an architecture test fails on any unnamed one.

### 8.2 Deferred: SQL Server RLS (designed and measured, not built in this round)

**Why deferred.** RLS needs two server-level changes that only a `sysadmin` of the instance
(`<db-host>`, which holds both KuyumSmartTest and PROD) can make. Nobody on the project holds that
role today (the user, 2026-10-29), and the app's logins are `db_owner` only:
- trace flag 11042, whose absence can return wrong results from `SESSION_CONTEXT` in a parallel plan on a reused
  session (Microsoft known issue). A security predicate cannot run without it;
- separate logins: a login without `ALTER ANY SECURITY POLICY` for the app, and a migrator.

This round builds nothing of it: no policy, no session-context interceptor, no self-check. What this round does
prepares it. The data scope (§7) is exactly what the interceptor would write, and every tenant-owned table gets
`TenantId` (§8.5). The design below is kept so it can be built when a `sysadmin` is available.

>
> - **Objects:** schema `Security`, holding the predicate function and the policy:
>   ```sql
>   Security.TenantPredicate(@TenantId int) RETURNS TABLE WITH SCHEMABINDING AS
>   RETURN SELECT 1 AS ok
>   WHERE @TenantId = CAST(SESSION_CONTEXT(N'TenantId') AS int)
>      OR CAST(SESSION_CONTEXT(N'Platform') AS bit) = 1
>   ```
>   This is the measured form (§3). The platform `OR` is needed and measured no worse than no RLS. The tenant-only
>   form regressed a plan 13×.
> - **Policy** `Security.TenantIsolation`:
>   - a FILTER predicate on every tenant table (every `ITenantEntity` table after §8.5, and `AspNetUsers`);
>   - a BLOCK predicate AFTER INSERT and AFTER UPDATE on the same tables.
> - **The policy is switched on per environment, not by the migration.** The migration creates it with
>   `STATE = OFF`; a scripted, explicit step in `Manage-KuyumSmart.ps1` switches it on. This matters because:
>   - KuyumSmartTest is shared by every local run on any branch, by the other sessions, by the hand-uploaded
>     Development package, and by the Azure Staging site (CI from `main`);
>   - Development applies pending migrations at startup (`DatabaseSeeder`).
>
>   A policy that switched itself on would lock out every build without the interceptor (0 rows, no login). It goes
>   on:
>   - in test containers: always;
>   - on KuyumSmartTest: once this work is on `main` and the Staging site runs it;
>   - on PROD: at release.
> - **Coverage is model-driven:** an integration test compares `sys.security_predicates` with the model's tenant
>   tables, so a new tenant entity without its predicate fails the build. The test fixture builds its schema from the
>   migrations, not `EnsureCreated`, so the policy exists in tests.
> - **The connection's scope:** `TenantSessionContextInterceptor : DbConnectionInterceptor` runs on every open, sync
>   and async, so a retry's reopen is covered:
>   `EXEC sys.sp_set_session_context N'TenantId', @t, 1; EXEC sys.sp_set_session_context N'Platform', @p, 1;`
> - **Database principals in Production:**
>   - **`kuyumsmart_app`:** read and write, `EXECUTE`, and what Hangfire's schema needs at runtime. No DDL, no
>     `ALTER ANY SECURITY POLICY`.
>   - **`kuyumsmart_migrator`:** `db_owner`, used only by `Manage-KuyumSmart.ps1` for migrations.
>   - **Development** keeps its `db_owner` login and its startup migration. Changing it would break every local run
>     and the shared test database; the Production self-check is what enforces the split.
>   - **Migration data steps** set `Platform` themselves. Policies bind `dbo` too.
> - **Trace flag 11042** on the SQL Server instance (startup flag) and in the test containers.
>   - KuyumSmartTest and PROD share one instance (`<db-host>`), so one restart covers both.
>   - Measured on the spike with RLS on: the duplicate rows are unchanged (15,197 reads, ~100 ms). A platform-wide
>     aggregate over 300,626 orders runs serial at 1.2 s, against 0.84 s parallel. Accepted: security first.
> - **Startup self-check in Production.** The app refuses to start when:
>   - the policy is missing or off;
>   - its own login holds `ALTER ANY SECURITY POLICY`.
> - **Rollback lever (documented, emergency only):** `ALTER SECURITY POLICY Security.TenantIsolation WITH (STATE = OFF)`,
>   run by the migrator.
>
> ### 8.3 What is SQL Server specific
>
> Only the policy migration (§8.2) and `TenantSessionContextInterceptor`.

### 8.3 What is SQL Server specific

Nothing in this round. When RLS is built: the policy migration and the session-context interceptor, kept in one place.

### 8.4 The paths the recon listed (each gets a test)

- **Identity:**
  - **Cookie re-check:** looks the user up in the scope of the principal being validated. `Tenant(claim)` for a tenant
    user, `Platform` for a SuperAdmin.
  - **Login:** looks the user name up through a platform service, keeping soft-delete.
  - **Impersonation start:** reads the target in `Platform` (soft-delete kept). Exit and the banner go through
    `IIdentityDirectory` (§8.6).
  - **SuperAdmin user management:** `AcrossTenants()`.
  - **The session-version raw `UPDATE`:** runs in the scope of the user it bumps.
- **Subscription status:** the database fetch runs `InTenantAsync(tenantId)`, so a caller's scope can never poison the
  cache. `ForTenant` keeps its explicit tenant.
- **The 19 SuperAdmin requests** (recon §2.1): reports, product list, export, search, trash, AI library and download,
  store pickers, users by tenant, subscription and usage.
  - Their `Platform` branch reads `AcrossTenants()`.
  - The guards read the whole handler, not only its first query: module-in-use, seats, last admin.
  - `GetAllTenants` no longer dereferences a missing subscription.
- **Markers that lie** (recon §6.9):
  - `GetProductsQuery`, `GetProductByIdQuery` and `GetDeletedProductsQuery` say what they are open to.
  - `GetProductByIdQuery` does not call a SuperAdmin the owner.
- **Anonymous:**
  - **Scan by short code and the product image:** resolve the tenant in one named platform lookup, then read in that
  tenant's scope.
  - **The `MapIdentityApi` routes:** unmapped if no client calls them. The builder checks the SPA and the docs first.
- **My calls** (§13): platform views keep resolving other tenants' user names; `SearchProductsQuery` stays open to
  `Platform` only if a platform screen calls it, and loses the marker otherwise.

### 8.5 Every tenant-owned table carries `TenantId`

Microsoft's first rule for a shared database is to store a tenant identifier in every table that contains
tenant-owned data. A child table without the column is reached only through its parent today: the EF filter does
not cover a direct read of it, and an RLS predicate (§8.2), which takes no joins, could not either.

- **Child tables:** every table reachable from a tenant entity by an owning foreign key gets `TenantId`, a composite
  foreign key to its parent's `(TenantId, Id)` alternate key (the `TrackedOrderLines` pattern), and becomes an
  `ITenantEntity`. The recon names `ProductImages`, `VaultUsers`, `SaleDocumentItems`, `SaleDocumentTenders`,
  `InventoryStockDetails`, `InventoryStockSnapshots`, `InventoryStockParticipants`, `TransferRequestItems` and
  `SubscriptionPeriods`. The builder enumerates the full list from the model.
- **Counter tables:** `ProductCodeCounters`, `SaleDocumentCounters` and `TrackedOrderCounters` already have the
  column; they become `ITenantEntity`.
- **The migration backfills `TenantId`** from the parent and fails, without dropping anything, if any row's parent
  is missing. This is the `LineChoices` count-guard pattern.
- **Outside both layers, written down as accepted:**
  - **Platform tables:** `Tenants`, `SubscriptionPlans`, `ExchangeRates`, `Categories`, `GoldCoins`,
    `CreativeDirections`, `AiStudioInspirations`, `FreezeList*`, `CreditPackages` (the platform's catalogue, no
    tenant FK).
  - **ASP.NET Identity's role, claim, login and token tables:** reached only by user id through `UserManager`; they
    hold no business data.

### 8.6 A fixed list of named platform lookups for tenant requests

Three tenant-scoped paths need one fact that lives outside the tenant:
- the e-mail and user-name uniqueness check, which spans every tenant and deleted accounts;
- the impersonator's name in the banner;
- the impersonator's row on exit.

They go through one service, `IIdentityDirectory`:
- each method runs in a platform child scope and returns the fact alone (a bool, a name);
- an architecture test pins its methods.

The exchange-rate snapshot's load (`ExchangeRateService`) is the second named lookup: it reads only the platform's
`ExchangeRates`, in a platform scope of its own, into the copy every caller shares, and nothing of the request steers
it. No other code opens a platform scope from a tenant request.

## 9. The duplicate rule

### 9.1 One engine, three readers

`OrderDuplicates` keeps the rule. Its data is two statements in the tenant's scope: first the repeat customers' keys
(each `CustomerKey` held by two or more counting orders), then, by those keys, their counting orders with each order's
`Id`, `Number`, `Status`, `OrderedAt`, `CustomerKey` and its pieces' `ProductName`, the keys in batches of at most
2,000 so EF never sends them as one JSON array. Two, because a single statement's plan follows whichever tenant
compiled it: under plans other tenants compiled, a big tenant read 17× its own plan's pages with the old SQL and 6.91×
with the keys in a subquery, and within 2× with the two statements (§9.3).

A pure function computes the pairs: same customer, a shared product, another order, `OrderedAt` within ±window days,
both ends inclusive. Readers:
- the "Mükerrerler" filter and its count (`FlaggedIdsAsync`);
- the list page's "others of this order" (`OfAsync`, asked for the page's customers only);
- the customers page's flag;
- the export.

### 9.2 Comparison semantics

The engine defines them, not today's SQL:
- `CustomerKey` is already folded, so it is compared ordinally.
- `ProductName` is compared under `tr-TR`, case-, width- and kana-insensitively; trailing spaces count on neither, as
  SQL Server's `=` pads.
- A piece list is reduced to one entry per (order, product).

That matches `Turkish_CI_AS` on Turkish case, width and kana; where it differs, on every host and on ICU or NLS
alone, is in `DuplicatePairs`' remarks.

A differential test runs the engine and today's SQL over the same seeded tenants and asserts equal sets. It covers
ties on `OrderedAt`, exact window edges, two pieces of one product in one order, cancelled, returned, dismissed,
resend and repair orders, and mixed-case product names.

### 9.3 Plan stability, proven

A Testcontainers test seeds a 9-order tenant and a several-thousand-order tenant. It runs the engine's query for the
small tenant first, then for the big one. It asserts that the big tenant's logical reads are within 2× of a run where the
big tenant compiled the plan first.

It must fail on today's SQL and pass on the new query.

### 9.4 Recount only when it can change

- **Server:** `OrdersChanged` gains `DuplicatesMayChange`. It is true when a saved `TrackedOrder` joined or left the
  rule (`TrackedOrder.InDuplicateRule`, asked of the order as it was and as it is: a parcel that leaves and arrives is
  no change, a cancel, a return, a reopen or a dismissal is), when one in it on either side changed `CustomerKey` or
  `OrderedAt`, when an order was deleted, when a piece was added, removed or changed `ProductName`, or when the
  tenant's `DuplicateWindowDays` moved (a change naming no order). It is set by `OrderChangeInterceptor`. The mapping
  move in `SetVariantMappingCommand` publishes false.
- **Client:** `OrderDuplicateAlerts` counts on start, on an arrival, on a stream resync, and on a change carrying the
  flag. A tab that falls 100 changes behind may have lost a flagged one, so the change bus lets it go, and its
  reconnect is a resync (`OrderChangeBus`).
- **The author's tab:** it hears its own change through the same stream, so `reloadOrders()` stops calling
  `refresh()`. The builder confirms the author's stream receives its own event; if it doesn't, the call stays,
  limited to duplicate-relevant saves.

### 9.5 Index audit (#239)

- **Convention:**
  - a primary key that leads with `TenantId` counts as covering (this removes the `AiStudioInspirationFavorites`
    duplicate, and the contrary comment goes);
  - the automatic lone `IsDeleted` index rule is removed.
- **Drop now** an index that meets all five:
  1. no code reader (recon-239);
  2. 0 reads in PROD's 30-day Query Store plans;
  3. not unique;
  4. not pinned by name in code or tests;
  5. not supporting a foreign key whose parent the code hard-deletes (8 parents, recon-239 §4).

  The three `IsDeleted` indexes PROD did read (`Products`, `Tenants`, `AiStudioAssets`): their recorded statements
  are replayed on KuyumSmartTest before and after the drop, and they go only if no statement gets worse.
- **The tool:** `tools/index-usage/` (committed). It reads Query Store's plans read-only, joins them to the index
  list, and prints the per-index reads. It is the same method this design used.
- **Thirty days after release,** the same tool and the same five rules decide the indexes this round could not
  judge, which are those whose plans change with the new filter.
- **One migration,** created on top of `AddTrackedOrderLastActivity`.

## 10. Proof (tests written first, each red before its fix)

1. **Isolation matrix.** For every tenant `DbSet`, child tables of §8.5 included, a tenant-A scope reads none of tenant
   B's rows, and a `None` scope reads nothing.
2. **Fail closed.**
   - `None` reads nothing.
   - `AcrossTenants()` throws outside `Platform`.
   - No unnamed `IgnoreQueryFilters()` in production code (architecture test).
   - The filter's SQL is `[TenantId] = @…` with no `OR` (`ToQueryString()`).
3. **Auth.**
   - A session survives the 3-minute re-check, impersonated sessions included.
   - Login and impersonation start work.
   - A SuperAdmin profile loads.
4. **Subscription cache.** A job or a platform caller never caches a wrong status for a tenant.
5. **Platform paths.** Each of the 19 requests behaves as before for a SuperAdmin; the guards count correctly.
6. **Coverage.**
   - Every table that holds tenant-owned rows is an `ITenantEntity` (a model test: every table reachable from a tenant
     entity by an owning foreign key, except §8.5's written-down list).
   - The `TenantId` backfill of §8.5 refuses a row without a parent (migration test on temp tables).
   - `IIdentityDirectory`'s method list is pinned.
7. **Duplicates.** The differential test (§9.2), the plan-stability test (§9.3), and the badge equals the list.
8. **Recount.**
   - A stage change publishes `DuplicatesMayChange = false`.
   - A cancel, a dismissal and an edit of customer, date or pieces publish true.
   - The client counts only on the right events.
9. **The whole suite stays green with Docker running:** backend, frontend (`TZ=UTC`), lint, build.

## 11. Docs

- `.claude/rules/backend.md`: scope, `AcrossTenants()`, no unnamed ignores, adding a tenant table. The
  sweep line that cites `BusinessMetricsService` gets fixed.
- `CLAUDE.md`: the tenant line (`ICurrentUser.TenantId` vs the data scope).
- A new `docs/platform/TENANT-ISOLATION.md`, owned in the update-reference table, plus `ORDER-TRACKING.md`'s
  duplicate section.
- Issues #261 and #239 get the outcome. Stale comments listed in recon §6.10 are fixed where they are touched.

## 12. Release (every PROD step waits for the user's explicit go)

1. **Where the work lives.**
   - Commits go on `feat/order-tracking` in the shared tree, through a private index; nothing is pushed unasked.
   - Every commit of this work starts with `🛡️`, followed by the usual `type(scope): subject`, for example
     `🛡️ fix(tenancy): the filter is one equality, and a tenantless scope reads nothing`. `git log --grep '^🛡️'`
     lists the work.
   - PR #263 is already merged. This work reaches `main` in a new PR from the same branch.
2. **Test:** KuyumSmartTest gets the migrations from a local run as today. The `TenantId` backfill runs there first.
3. **PROD:**
   1. `app_offline.htm` in;
   2. migrations through `Manage-KuyumSmart.ps1` (the backfill guard stops the release on a parentless row);
   3. new files;
   4. `app_offline.htm` out;
   5. check Query Store for the duplicate query, and the logs for 500s and sign-outs.
4. **RLS later:** the moment a `sysadmin` is available, §8.2 is built as its own round.

## 13. Calls made by the author (for the user to check)

1. Stay on SQL Server. RLS, when it is built, keeps its two SQL Server specific pieces in one place (§8.3).
2. RLS is designed with the platform-`OR` predicate (measured), and deferred (the user: no `sysadmin`).
3. The duplicate rule moves to repeat-customer rows plus a C# engine. RECOMPILE was measured and rejected: it burns
   compile CPU on every count and hides the cause.
4. No cross-tab sharing of the count.
5. A tenantless request of a SuperAdmin runs in `Platform`. Platform views keep resolving other tenants' user names.
6. Index drops need all five pieces of evidence. The remainder waits 30 days of post-release Query Store data under
   the same rules.
7. Every tenant-owned child table gains `TenantId` (§8.5), now, without RLS. It is Microsoft's first rule for a
   shared database, it puts the child tables under the EF filter, and it is what RLS will need. It is the largest
   addition to the scope.
8. Tenant requests reach the platform scope only through two named lookups (§8.6): `IIdentityDirectory`'s fixed list
   and the exchange-rate snapshot's load, which reads only platform rates and which the request cannot steer.
9. Every commit of this work is marked `🛡️` (§12).

## 14. Left to the builder

Names of types and files, the order of tasks, and the exact list of indexes the tool clears for dropping at build
time.
