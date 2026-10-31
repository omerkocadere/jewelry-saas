# Tenant isolation

Many tenants share one database. A tenant's rows are read and written only in that tenant's scope, and the boundary
is the EF tenant filter fed by the data scope. Each part's own remarks hold its detail; this is how they fit.

> Vocabulary (tenant vs store, and "shop" only for ikas's web shop) is in `.claude/CLAUDE.md`.

## How the parts fit

- **Two questions, two services.** `ICurrentUser` (the claims) answers who is asking: roles, policies,
  `ITenantScoped`'s refusal, the owner check. The data scope (`IDataScope.Current`, a `DataScope` of `None`,
  `Tenant(id)` or `Platform`) answers whose rows: the tenant filter compares with it, a new row takes it when it is
  added, the caching behaviours prefix keys with it, and `AcrossTenants()` asks it. In a tenant user's
  request both name the same tenant. They part in a runner's child scope and for a paired TV, so what belongs to the
  rows (a cache key, a version) takes the scope's.
- **One scope per unit of work, set once** (`DataScopeHolder.SetOnce`; its remarks say why a second value and an
  unset read throw). A scope is made by `DataScope`'s factories alone: its constructor is private and its parts
  read-only, so no `new` or `with` makes a tenant's.
- **Where a scope comes from.**
  - A request: `DataScopeMiddleware`, straight after `UseAuthentication()`
    (`DataScopeMiddlewareTests.Pipeline_sets_the_scope_before_any_reader` reads the order off `Program.cs`). The scope
    is `PrincipalScope`'s answer, the one rule from who someone is to whose rows; the cookie's re-check asks it too.
  - Work with no request behind it (a Hangfire job, a hosted service, the seeder) names its scope through
    `IDataScopeRunner`: `InTenantAsync(id, work)` or `InPlatformAsync(work)`. Each call opens a child DI scope, so
    the work's own `DbContext` carries the scope and the caller's is left as it was.
- **Background work names its scope.** `RecurringJobsKeeper` registers the recurring jobs. A sweep reads across
  tenants in the platform scope. A dispatcher (`OrderTrackingSyncJob.DispatchAsync`,
  `InvoiceAutoIssueJob.DispatchAsync`) lists the tenants with work there and queues one turn each; the turn
  (`RunTenantAsync`) runs `InTenantAsync`, so the tenant filter is all that narrows it. A job that carries only a row's
  id (`AiStudioRenderJob`) reads the row's tenant across tenants first, then runs in it.
- **Work for a tenant named as a parameter runs in that tenant** (`InTenantAsync(id)`), not in the caller's scope.
  The subscription status (`CachedSubscriptionStatusService`) is fetched that way, so a job's or the platform's scope
  never caches a wrong status under a tenant's key.
- **A tenant's request reaches the platform scope only through named lookups**, each in a platform scope of its own,
  returning a fact that nothing of the request steers: `IIdentityDirectory` (the e-mail and user-name checks across
  every tenant, the impersonator's name and account; `IdentityDirectoryTests` pins its members) and the rate
  snapshot's load (`ExchangeRateService`), the platform's own rates that every caller shares. It reaches another
  tenant's scope only through `InTenantAsync` (Traps).

## The tenant filter

- **One equality on the scope's tenant, failing closed** (`QueryFilterConventions`, whose remarks give its SQL;
  `FailClosedFilterTests.Tenant_filter_is_one_equality` holds it): every index that leads with `TenantId` seeks, and
  `None` and `Platform` read no tenant's rows, only the platform's own accounts.
- **Reading across tenants is said, and only in the platform scope.**
  - `AcrossTenants()` (`TenancyQueryExtensions`) lifts the tenant filter by name, keeps soft delete, and throws in any
    other scope.
  - `WithinScope()` is the read a SuperAdmin and a tenant share: across tenants in the platform scope, the filter's
    own rows otherwise.
  - A platform read for one named tenant is either of them plus an explicit `Where(x => x.TenantId == id)`. No other
    EF read names a tenant by hand.
- **A new row takes the scope's tenant when it is added** (`ApplicationDbContext.TakeTheScopesTenant`), before EF
  copies a new parent's key into the rows that point at it: a saved row's tenant is part of its key and cannot change
  (`TenantStampTests`). A new parent is added (`Add`), not left for EF to find through a saved row's navigation. A
  platform write stamps nothing: it sets `TenantId` itself, and a period a payment opens takes its subscription's.
  Work whose scope was never set adds no tenant row and saves nothing: it throws `No data scope`.
- **Raw SQL is outside the filter.** `Database.SqlQuery`, `ExecuteSql` and the stored procedures read and write past
  it, so each names its tenant, or a parent the filter has already checked.
- **No other lift, and every scope opened is listed.** `TenancyArchitectureTests` parse the production sources as C#
  syntax trees, and the tenant-scope guard compiles them and resolves each call through the semantic model, so no
  spelling, `using static`, alias or line split gets past them:
  - no unnamed `IgnoreQueryFilters()`;
  - filters are lifted only in `TenancyQueryExtensions` (the tenant filter) and `QueryableExtensions` (soft delete:
    `WithDeleted()`, `OnlyDeleted()`);
  - a platform scope is opened (`InPlatformAsync`, or `DataScope.Platform` named) only by the files in
    `PlatformScopeOpeners`, each with why it is no tenant's request or which fact it returns. A new dispatcher or
    sweep adds itself there;
  - a tenant's scope is opened, set or named — `InTenantAsync`, `DataScopeHolder.SetOnce`, `PrincipalScope.Of`,
    `DataScope.Tenant` — or a tenant handed to a service that opens one (the credit wallet, the subscription status,
    the order sync's run-now, the tenant-invoicing reading of a plan), only by the members in `TenantScopeOpeners`,
    keyed by type and member, each with where its tenant comes from. A new caller adds itself there;
  - both lists are exact both ways;
  - production code has no `#if`, the generated PayFlex client (`Reference.cs`) aside. The guards parse with no
    symbols, so code behind one would go unseen.

  Tests are outside the guards and lift filters freely to arrange and assert.
- **The filter does not narrow to a store.** `StockOfficer` and `StoreStaff` are store-scoped; their handlers check the
  store (`.claude/rules/backend.md`).

## Traps

- **The cookie's re-check runs before the request has a scope.** `SessionVersionStampValidator` runs inside
  authentication, ahead of `DataScopeMiddleware`, so it looks its user up in a child scope of the principal's own,
  by the same `PrincipalScope`: its tenant, or the platform for a SuperAdmin. A principal with neither has no scope,
  and its cookie is rejected.
- **A paired TV is authenticated at authorization**, after `DataScopeMiddleware`, so its request reads as `None`.
  Every board read opens the TV's tenant (`PriceScreenStream`, `PriceScreens`).
- **`InTenantAsync` opens any tenant from an `int`.** A tenant user's request that opens one takes the tenant from
  its claim or a row it already holds, never from its body or route; only a SuperAdmin's request names a tenant
  itself. Two anonymous routes are the exception: the scan (`scan/{code}`) and the product image (`image/{shortCode}`)
  read one piece in the tenant a caller-supplied ShortCode decodes to. A ShortCode is obfuscation, not a secret
  (Sqids with a fixed alphabet and no key), so anyone with the source can make one for any piece of any tenant. A
  stranger's scan then meets the public-visibility gate (`ScanProductQuery`). The image endpoint has none
  (`GetProductImageQuery`); it asks only the RFID fleet's one shared `X-Device-Key`, which names no tenant, so whoever
  holds that key gets any piece's photo. The TV board reads in its cookie's tenant.
  `TenantScopeOpeners` holds each caller with its source.
- **A `None` scope reads the platform's accounts** (`TenantId IS NULL`). Anonymous paths reach accounts only through
  `IdentityDirectory` (the login's lookup). ASP.NET Identity's own routes (`MapIdentityApi`) are not mapped
  (`AccountRoutesTests`). The login and an impersonation's exit write the session version where the account lives
  (`IdentityDirectory.IncrementSessionVersionAsync`), since neither request stands there.

## Tenant-owned tables

- **Every table that holds a tenant's rows carries `TenantId` and is an `ITenantEntity`**, child tables included, so a
  direct read of a child is filtered on its own column, not only through its parent.
  `TenantOwnedTablesTests.Every_table_holding_tenant_rows_is_a_tenant_entity` walks the model: a table reached from a
  tenant's row by a foreign key that cannot be empty must be one. ASP.NET Identity's role, claim, login and token rows
  are excused: they are reached by user id through `UserManager` and hold no business data. A platform table (a
  catalogue, `Tenants` itself) has neither a tenant column nor a tenant foreign key.
- **Every key between two tenant tables is the pair**: `(TenantId, ParentId)` to the parent's alternate key
  `(TenantId, Id)`, a child's key to its parent and a reference that places a row (its store, drawer, piece or
  customer) alike (`TrackedOrderConfiguration` is the pattern). The database refuses a row that points at another
  tenant's, whatever wrote it, and setting a parent's `TenantId` fills its new children's through the key
  (`LineChoiceTenancyTests`).
  - `TenantOwnedTablesTests.Every_key_between_two_tenant_tables_holds_the_tenant` derives the keys from the model, so a
    new key is held without anyone listing it. It excuses only `KeysOutsideThePair`, each with its reason, and fails
    on an entry that is gone or paired since: the keys to an account (`AspNetUsers.TenantId` may be empty, so no pair
    can name it) and a vault movement's key to its transaction, `(VaultTransactionId, VaultId)`, which holds the tenant
    through the drawer.
  - A pair key never sets null on delete: SQL Server would null the row's tenant with its parent. The payment's key to
    its period, `SetNull` before, is `ClientSetNull`: nothing deletes a period.
  - `OwningKeys` holds a child table's key with its delete behaviour, and an owned type's; a new child adds itself
    there.
- **A migration that adds `TenantId` to existing rows backfills it from the parent**, and fails without dropping
  anything if a row has no parent: the count guard of `TenantOwnedChildTables`. The rule then holds as `NOT NULL` and
  as the composite key. One that makes a key the pair counts the rows that point at another tenant's parent first, and
  stops before any key is dropped (`TenantPairKeys`).
- **The stored procedures ship in migrations.** The scan procedures write tenant tables too: they write the
  count's `TenantId` they are handed (`@TenantId`), and the pair refuses a row whose tenant is not its count's. A
  migration `CREATE OR ALTER`s them in its own transaction, and
  `Infrastructure/Data/Scripts/*.sql` holds their current text. `ProcedureScriptsTests` migrates a fresh database and
  holds every procedure equal to its script, SET options included, so a procedure change is a new migration plus the
  script edit.
- **The PROD migration review flags a danger in every step** (`Get-MigrationDigest` in `Manage-KuyumSmart.ps1`),
  inside a procedure's body too, and refuses a script it cannot read whole rather than summarising part of it.

## One plan, many tenants

SQL Server caches one plan per statement for tenants of very different sizes. The equality filter keeps every
`TenantId`-leading index seekable. Where a statement's best plan still depends on the tenant's size, shape the
statement so that any tenant's plan stays near the tenant's own; a plan guide, `OPTION (RECOMPILE)` or
`OPTIMIZE FOR` is not the fix. The duplicate rule is the worked case, see
[ORDER-TRACKING.md](../order-tracking/ORDER-TRACKING.md) and `DuplicatePlanStabilityTests`. Which indexes the
convention adds is in `.claude/rules/backend.md` → Conventions; reads per index come from `tools/index-usage/`.

## Tests

- **`SqlServerFixture` runs under PROD's collation**, `Turkish_CI_AS`, for the server, `tempdb` and every database, so
  a test of Turkish case answers as PROD does.
- **Trap: a database EF creates turns `READ_COMMITTED_SNAPSHOT` on**, which PROD runs without, so a lock test would
  pass there and wait on PROD. It also takes the server's collation. Every test database is made by
  `SqlServerFixture.CreateDatabaseAsync` and checked by `AssertAsProdAsync`; a test that changes a whole database
  takes its own (`OwnDatabase`).
- A test reads in a scope it names: `fixture.CreateContext(DataScope.Tenant(id))`, or `DataScope.Platform`.
- **The fixture's database holds tenant 1**, the one `FakeCurrentUser` stands in by default
  (`FakeCurrentUser.DefaultTenant`): `SqlServerFixture` writes its bare row under that id before any test runs, so it
  does not depend on which class runs first. A test that seeds through the default session finds it there; one that
  changes, deletes or counts a tenant makes its own (`TenantSeed.TenantAsync`). An `OwnDatabase` holds no tenant 1.
  Measured 2026-10-31: every test folder passes alone, and 373 of 374 classes do; the one that did not,
  `PriceScreenStreamTests`, fails under CPU load (its fake clock outruns the stream loop), not by order.
- `FailClosedFilterTests` runs the isolation matrix over every tenant entity of the model. `BackgroundEntryPointTests`
  runs the seeder, every hosted service and every Hangfire job once, and fails on any that reads before it names its
  scope.

## Not built: SQL Server row-level security

A second, database-enforced layer is designed and measured but not built. Its predicate needs trace flag 11042 on the
instance, and the app needs a login without `ALTER ANY SECURITY POLICY`; only a `sysadmin` of the instance can provide
either. The design is in §8.2 of
[the tenant-isolation spec](../superpowers/specs/2026-10-29-tenant-isolation-design.md): the predicate, the policy
switched on per environment, the session-context interceptor, the two logins and the startup self-check. What it needs
from the app is in place: the data scope is what the interceptor would write, and every tenant-owned table has the
column a predicate would read.
