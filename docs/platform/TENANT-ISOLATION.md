# Tenant isolation

Many tenants share one database. A tenant's rows are read and written only in that tenant's scope, and the boundary
is the EF tenant filter fed by the data scope. Each part's own remarks hold its detail; this is how they fit.

> Vocabulary (tenant vs store, and "shop" only for ikas's web shop) is in `.claude/CLAUDE.md`.

## How the parts fit

- **Two questions, two services.** `ICurrentUser` (the claims) answers who is asking: roles, policies,
  `ITenantScoped`'s refusal, the owner check. The data scope (`IDataScope.Current`, a `DataScope` of `None`,
  `Tenant(id)` or `Platform`) answers whose rows: the tenant filter compares with it, `TenantEntityInterceptor` stamps
  new rows with it, the caching behaviours prefix keys with it, and `AcrossTenants()` asks it. In a tenant user's
  request both name the same tenant. They part in a runner's child scope and for a paired TV, so what belongs to the
  rows (a cache key, a version) takes the scope's.
- **Set once, then fixed** (`DataScopeHolder`, one per DI scope). A second, different value throws. Reading it before
  it is set throws too, so a path that skipped the pipeline or the runner fails where it reads, instead of reading as
  no one or as everyone.
- **Where a scope comes from.**
  - A request: `DataScopeMiddleware`, straight after `UseAuthentication()`. A tenant claim gives that tenant (an
    impersonated session carries the target's), a SuperAdmin without one gets the platform, anyone else `None`.
  - Work with no request behind it (a Hangfire job, a hosted service, the seeder) names its scope through
    `IDataScopeRunner`: `InTenantAsync(id, work)` or `InPlatformAsync(work)`. Each call opens a child DI scope, so
    the work's own `DbContext` carries the scope and the caller's is left as it was.
- **Background work dispatches per tenant.** `RecurringJobsKeeper` registers the recurring jobs. A dispatcher
  (`OrderTrackingSyncJob.DispatchAsync`, `InvoiceAutoIssueJob.DispatchAsync`) lists the tenants with work in the
  platform scope and queues one turn each; the turn (`RunTenantAsync`) runs `InTenantAsync`, so the tenant filter is
  all that narrows it. A job that carries only a row's id (`AiStudioRenderJob`) reads the row's tenant across tenants
  first, then runs in it.
- **Work for a tenant named as a parameter runs in that tenant** (`InTenantAsync(id)`), not in the caller's scope.
  The subscription status (`CachedSubscriptionStatusService`) is fetched that way, so a job's or the platform's scope
  never caches a wrong status under a tenant's key.
- **A tenant's request leaves its tenant only through `IIdentityDirectory`**: the e-mail and user-name checks across
  every tenant, and the impersonator's name. Each is read in a platform scope of its own and comes back as the fact
  alone. `IdentityDirectoryTests` pins its members, so a new way out is added on purpose.

## The tenant filter

- **One equality.** `QueryFilterConventions` gives every `ITenantEntity` `e.TenantId == scope.TenantId`. The SQL is
  `[TenantId] = @…` with nothing beside it, so every index that leads with `TenantId` can seek
  (`FailClosedFilterTests.Tenant_filter_is_one_equality`).
- **It fails closed.** A scope with no tenant, `None` or `Platform`, reads no tenant's rows. The accounts
  (`IMayBelongToTenant`) take the same comparison on a nullable column, which EF turns into `TenantId IS NULL` there:
  `None` and `Platform` read the platform's own accounts and no tenant's.
- **Reading across tenants is said, and only in the platform scope.**
  - `AcrossTenants()` (`TenancyQueryExtensions`) lifts the tenant filter by name, keeps soft delete, and throws in any
    other scope.
  - `WithinScope()` is the read a SuperAdmin and a tenant share: across tenants in the platform scope, the filter's
    own rows otherwise.
  - A platform read for one named tenant is either of them plus an explicit `Where(x => x.TenantId == id)`. That is
    the only hand-written tenant predicate in EF code.
- **A platform write stamps nothing.** `TenantEntityInterceptor` has no tenant to give in the platform scope, so a
  platform write of a tenant's row sets `TenantId` itself; a period a payment opens takes its subscription's.
- **Raw SQL is outside the filter.** `Database.SqlQuery`, `ExecuteSql` and the stored procedures read and write past
  it, so each names its tenant, or a parent the filter has already checked.
- **No other lift.** `TenancyArchitectureTests` parse the production sources as C# syntax trees, so no spelling,
  alias or line split gets past them:
  - no unnamed `IgnoreQueryFilters()`;
  - filters are lifted only in `TenancyQueryExtensions` (the tenant filter) and `QueryableExtensions` (soft delete:
    `WithDeleted()`, `OnlyDeleted()`);
  - a platform scope is opened (`InPlatformAsync`, or `DataScope.Platform` named) only by the files in
    `PlatformScopeOpeners`, each with why it is no tenant's request. A new dispatcher or sweep adds itself there,
    and the list is exact both ways;
  - production code has no `#if`. The guards parse with no symbols, so code behind one would go unseen.

  Tests are outside the guards and lift filters freely to arrange and assert.
- **The filter does not narrow to a store.** `StockOfficer` and `StoreStaff` are store-scoped; their handlers check the
  store (`.claude/rules/backend.md`).

## Traps

- **The cookie's re-check runs before the request has a scope.** `SessionVersionStampValidator` runs inside
  authentication, ahead of `DataScopeMiddleware`, so it looks its user up in a child scope of the principal's own:
  its tenant, or the platform.
- **A paired TV is authenticated at authorization**, after `DataScopeMiddleware`, so its request reads as `None`.
  Every board read opens the TV's tenant (`PriceScreenStream`, `PriceScreens`).
- **`InTenantAsync` from a request has no guard**, unlike the platform scope. A request that opens another tenant's
  scope takes the tenant from the row it serves, never from a value the caller picks. The scan and the product image
  read in the tenant a ShortCode encodes, and a stranger then meets the public-visibility gate (`ScanProductQuery`);
  the TV board reads in its cookie's tenant.
- **A `None` scope reads the platform's accounts** (`TenantId IS NULL`). Anonymous paths reach accounts only through
  `IdentityDirectory`: the login's lookup. The login and an impersonation's exit write the session version where the
  account lives (`IdentityDirectory.IncrementSessionVersionAsync`), since neither request stands there.

## Tenant-owned tables

- **Every table that holds a tenant's rows carries `TenantId` and is an `ITenantEntity`**, child tables included, so a
  direct read of a child is filtered on its own column, not only through its parent.
  `TenantOwnedTablesTests.Every_table_holding_tenant_rows_is_a_tenant_entity` walks the model: a table reached from a
  tenant's row by a foreign key that cannot be empty must be one. ASP.NET Identity's role, claim, login and token rows
  are excused: they are reached by user id through `UserManager` and hold no business data. A platform table (a
  catalogue, `Tenants` itself) has neither a tenant column nor a tenant foreign key.
- **A child is held to its parent's tenant by the pair.** Its foreign key is `(TenantId, ParentId)` to the parent's
  alternate key `(TenantId, Id)` (`TrackedOrderConfiguration` is the pattern). The database refuses a child under
  another tenant's parent, and setting the parent's `TenantId` fills its children's through the key
  (`LineChoiceTenancyTests`).
  - `TenantOwnedTablesTests.OwningKeys` lists each pair with its delete behaviour. The model test does not derive
    that list, so **a new child table adds its pair there**, or a single-column key passes unseen.
- **A migration that adds `TenantId` to existing rows backfills it from the parent**, and fails without dropping
  anything if a row has no parent: the count guard of `TenantOwnedChildTables`. The rule then holds as `NOT NULL` and
  as the composite key.
- **The stored procedures ship in migrations.** The scan procedures write tenant tables too, and set a child's
  `TenantId` from its parent. A migration `CREATE OR ALTER`s them in its own transaction, and
  `Infrastructure/Data/Scripts/*.sql` holds their current text. `ProcedureScriptsTests` migrates a fresh database and
  holds every procedure equal to its script, SET options included, so a procedure change is a new migration plus the
  script edit.
- **The PROD migration review reads every step** (`Get-MigrationDigest` in `Manage-KuyumSmart.ps1`), a procedure's body
  included, and refuses a script it cannot read whole rather than summarising part of it.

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
