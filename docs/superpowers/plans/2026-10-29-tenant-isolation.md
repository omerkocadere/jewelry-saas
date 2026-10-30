# Tenant isolation, the duplicate rule, and the index audit: implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or
> superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Fail-closed tenant isolation with an explicit data scope (#261), a duplicate rule whose cost is bounded
whatever tenant compiled its plan, recounts only when duplicates can change, `TenantId` on every tenant-owned table,
and an evidence-based index cleanup (#239).

**Architecture:** One scoped `DataScope` (`None` / `Tenant(id)` / `Platform`) answers "whose rows" for every unit of
work. HTTP sets it after authentication, background work gets it through `IDataScopeRunner` child scopes, and the
EF tenant filter becomes the single equality `TenantId = @tenant`. Cross-tenant reads are `AcrossTenants()` and work
only in `Platform`. SQL Server RLS is designed and deferred: it needs a `sysadmin`, and the project has none.

**Tech Stack:** .NET 10 / C# 14, EF Core 10 (named query filters), ASP.NET Core Identity (cookies), SQL Server
2022 (compatibility 160), Hangfire, xUnit with Testcontainers, Angular 22.

**Spec:** `docs/superpowers/specs/2026-10-29-tenant-isolation-design.md`. The recon reports it cites,
`recon-261.md` and `recon-239.md`, are in this plan's SDD workspace. The controller gives each implementer the path.

## Global Constraints

- **Branch and tree.** Branch `feat/order-tracking`, in the shared working tree. Never switch or create a branch,
  never push, never leave anything staged in the real index. Another session (`kuyumsmart-saas-fe`) works in the
  same tree: commit only files this task touched.
- **Commits** go through a private index, one per task, with the subject starting `🛡️ ` then `type(scope): subject`.
  Example: `🛡️ feat(tenancy): one data scope for every unit of work`. The body ends with
  `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Recipe, from the repo root, with `$P` a file listing the
  task's paths and `$M` the message file:
  ```bash
  idx="$(cygpath -w "$(git rev-parse --absolute-git-dir)")\\commit-index"; rm -f "$idx"; old=$(git rev-parse HEAD)
  GIT_INDEX_FILE="$idx" git read-tree "$old"; GIT_INDEX_FILE="$idx" git add -A --pathspec-from-file="$P"
  new=$(git commit-tree "$(GIT_INDEX_FILE="$idx" git write-tree)" -p "$old" -F "$M"); rm -f "$idx"
  git update-ref refs/heads/feat/order-tracking "$new" "$old" && git reset -q HEAD --pathspec-from-file="$P"
  ```
  If `update-ref` refuses because HEAD moved, rebuild on the new HEAD, never force. Afterwards
  `git diff --cached --name-only` is empty.
- **Running things.** 5122 and 4201 belong to the user.
  - Backend tests: `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt`. Docker must run; a
    run with skipped SQL tests is not green.
  - Frontend: `cd src/angular && TZ=UTC npx ng test --watch=false`, then `npm run lint`, then
    `npx ng build --output-path ../../.superpowers/ng-check`. Never `npm run build`, which writes wwwroot and stops
    the user's `dotnet watch`.
  - Formatting before each commit: `cd src/backend && dotnet csharpier format <changed .cs files>`, and
    `npx prettier --write` for changed Angular files.
- **Migrations.** `dotnet ef migrations add {Name} --project src/backend/Infrastructure --startup-project src/backend/Api --output-dir Data/Migrations`,
  built around the running backend as in memory `build-while-backend-runs.md`. Data steps are
  `internal static string …Sql(...)` wrapped in `EXEC(N'…')` and tested on temp tables (the `LineChoices` pattern).
  The first migration of this plan goes on top of `20261029085829_AddTrackedOrderLastActivity`.
- **API client.** Regenerate it per `CLAUDE.md`, from a second backend on 5123 built from the working tree. Never
  hand-edit `src/angular/src/app/core/api/`.
- **Banned anywhere (spec §6).** Plan forcing, `RECOMPILE`, `OPTIMIZE FOR`, new `FORCESEEK`, an `OR` in the tenant
  filter, an unnamed `IgnoreQueryFilters()` in production code, a compatibility shim, a feature flag for the old
  filter.
- **Cross-tenant reads.** `AcrossTenants()` only, and only where the scope is `Platform`. A platform read for one named
  tenant is `AcrossTenants()` plus an explicit `Where(x => x.TenantId == id)`.
- **No UI text changes.** If an error key is added, all six localisation files get it.
- **Docs** follow the project's comment style: rationale in `<remarks>`, no story.

## Review Focus

1. **A scope opened per tick of a long-lived stream** (`PriceScreenStream`, the notifications SSE): each tick must
   read in the TV's or user's tenant. Tested in Task 6.
2. **Impersonation start and exit:** the SuperAdmin's session becomes the target's tenant and comes back to
   `Platform`. The banner still names the impersonator. Tested in Task 2.
3. **A Hangfire job or `BackgroundService` that reaches the database without a scope** must fail loudly once
   Task 7 makes an unset scope throw. Task 7 runs every job entry point once (test
   `Every_background_entry_point_establishes_a_scope`).
4. **A middleware that reads the database before `DataScopeMiddleware`** (subscription status, identity
   enrichment) reads in the right scope. Tested in Task 1 (`Pipeline_sets_the_scope_before_any_reader`).
5. **A tenant that only ever writes (the TV pairing, the order sync's first run)** gets its rows stamped with its own
   `TenantId` by `TenantEntityInterceptor` reading the scope. Tested in Task 1.

---

### Task 1: The data scope

**Files:**
- Create:
  - `src/backend/Application/Common/Tenancy/DataScope.cs`
  - `src/backend/Application/Common/Interfaces/Tenancy/IDataScope.cs`
  - `src/backend/Application/Common/Interfaces/Tenancy/IDataScopeRunner.cs`
  - `src/backend/Application/Common/Extensions/TenancyQueryExtensions.cs`
  - `src/backend/Infrastructure/Tenancy/DataScopeHolder.cs`
  - `src/backend/Infrastructure/Tenancy/DataScopeRunner.cs`
  - `src/backend/Api/Middleware/DataScopeMiddleware.cs`
- Modify:
  - `src/backend/Infrastructure/Data/ApplicationDbContext.cs`: the constructor takes `IDataScope`, and
    `CurrentTenantId => dataScope.Current.TenantId`.
  - `src/backend/Application/Common/Interfaces/IApplicationDbContext.cs`: add `DataScope DataScope { get; }`.
  - `src/backend/Infrastructure/Data/Interceptors/TenantEntityInterceptor.cs`: stamp from `IDataScope`'s `TenantId`,
    not `ICurrentUser`.
  - `src/backend/Infrastructure/Identity/SessionVersionStampValidator.cs`: the user lookup runs in a child scope.
  - `src/backend/Api/Program.cs`: `app.UseDataScope()` immediately after `app.UseAuthentication()` (line 111).
  - DI registration in Infrastructure and Api.
  - `src/backend/Tests/TestSupport/SqlServerFixture.cs`: `CreateContext` maps its `ICurrentUser` to a scope.
  - `src/backend/Infrastructure/Data/Seeders/DatabaseSeeder.cs` and every `BackgroundService` / Hangfire job entry
    point (recon-261 §2.4 table) run their body in `InPlatformAsync`.
- Test:
  - `src/backend/Tests/Tenancy/DataScopeTests.cs`
  - `src/backend/Tests/Tenancy/DataScopeMiddlewareTests.cs`
  - `src/backend/Tests/Tenancy/AcrossTenantsTests.cs`
  - `src/backend/Tests/Identity/SessionVersionStampValidatorTests.cs` (extend if it exists)

**Interfaces:**
- Produces:
  - `public enum DataScopeKind { None, Tenant, Platform }`
  - `public readonly record struct DataScope(DataScopeKind Kind, int? TenantId)` with the statics `None`, `Platform`
    and `Tenant(int id)`, and the properties `IsPlatform` and `IsTenant`.
  - `public interface IDataScope { DataScope Current { get; } }`
  - `DataScopeHolder : IDataScope`, scoped, with `void Set(DataScope scope)`.
    - Setting the same value again is a no-op.
    - Setting a different value after a set, or any value after `Current` was read, throws
      `InvalidOperationException`.
    - Reading while unset returns `DataScope.None` in this task. Task 7 makes it throw.
  - `public interface IDataScopeRunner` with:
    - `Task InTenantAsync(int tenantId, Func<IServiceProvider, Task> work)`
    - `Task<T> InTenantAsync<T>(int tenantId, Func<IServiceProvider, Task<T>> work)`
    - `Task InPlatformAsync(Func<IServiceProvider, Task> work)`
    - `Task<T> InPlatformAsync<T>(Func<IServiceProvider, Task<T>> work)`

    Each opens a child async DI scope, sets its holder, runs `work`, and disposes the scope.
  - `public static IQueryable<T> AcrossTenants<T>(this DbSet<T> set) where T : class`: throws
    `InvalidOperationException("A cross-tenant read needs the platform scope")` unless the owning context's
    `DataScope.IsPlatform`; otherwise `set.IgnoreQueryFilters([QueryFilters.Tenant])`. Reach the context through
    `set.GetService<ICurrentDbContext>().Context` as `IApplicationDbContext`.
  - `DataScopeMiddleware` (`app.UseDataScope()`):
    - an authenticated principal with a tenant claim → `Tenant(tenant)`; impersonation carries the target's claim;
    - an authenticated SuperAdmin without one → `Platform`;
    - anything else → `None`.

- [ ] **Step 1: Write the failing tests**
  - `DataScopeTests`:
    - `Reading_an_unset_scope_reads_none`
    - `Setting_the_same_scope_twice_is_allowed`
    - `Setting_a_different_scope_throws`
    - `Setting_after_a_read_throws`
    - `Runner_gives_the_child_its_own_scope_and_leaves_the_parent_unset`
    - `Runner_child_context_filters_to_its_tenant` (SQL fixture, two tenants seeded; a `Products` count in
      `InTenantAsync(1)` equals tenant 1's rows)
  - `DataScopeMiddlewareTests`:
    - `A_tenant_user_gets_their_tenant`
    - `An_impersonated_session_gets_the_target_tenant`
    - `A_SuperAdmin_without_a_tenant_gets_platform`
    - `An_anonymous_request_gets_none`
    - `Pipeline_sets_the_scope_before_any_reader`: `WebApplicationFactory` request; the subscription middleware's
      read sees the tenant scope.
  - `AcrossTenantsTests`:
    - `AcrossTenants_outside_platform_throws`, for `Tenant` and for `None`
    - `AcrossTenants_in_platform_reads_every_tenant_and_keeps_soft_delete`: a soft-deleted product stays hidden.
  - Stamping and the cookie re-check:
    - `A_write_in_a_tenant_scope_is_stamped_with_that_tenant`: an `ITenantEntity` added with `TenantId = 0` in
      `InTenantAsync(7)` is saved with 7.
    - `The_security_stamp_check_finds_the_user_in_the_principals_own_scope`: the validator, called with an unset
      request scope, finds a tenant user and leaves the request scope unset.
- [ ] **Step 2: Run them and see them fail.** Run:
  `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "FullyQualifiedName~Tenancy|FullyQualifiedName~SessionVersionStamp"`.
  Expected: compile errors, then failures.
- [ ] **Step 3: Implement the types above.**
  - `SessionVersionStampValidator` overrides `VerifySecurityStamp`. It reads the user id and the tenant claim from
    the principal and runs the lookup and the stamp/version comparison in `runner.InTenantAsync(tenant)`, or in
    `InPlatformAsync` when there is no tenant, resolving `UserManager<ApplicationUser>` from the child provider. It
    returns the user it found.
  - The background entry points: wrap the body, change nothing inside.
- [ ] **Step 4: Run the new tests and then the whole backend suite.** Run
  `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt`. Expected: all pass, 0 skipped.
  Behaviour is unchanged because the filter is still today's.
- [ ] **Step 5: Format and commit.** Message: `🛡️ feat(tenancy): one data scope for every unit of work`.

### Task 2: Identity paths

**Files:**
- Create:
  - `src/backend/Application/Common/Interfaces/Authentication/IIdentityDirectory.cs`
  - `src/backend/Infrastructure/Identity/IdentityDirectory.cs`
- Modify (recon-261 §2.6, §2.2 for user management):
  - `Infrastructure/Authentication/UserAuthService.cs`: login lookup, impersonation start, exit.
  - `Infrastructure/Identity/UserManagerService.cs`: e-mail check, and the SuperAdmin update / delete / reset /
    get-all / last-admin paths.
  - `Application/Users/GetProfile/GetUserProfileQuery.cs`: the banner.
  - `Application/Users/Search/SearchUsersQuery.cs`
  - `Application/Users/GetByTenant/GetUsersByTenantQuery.cs`
  - `GetAllUsersQuery`, `UserStatisticsService`
  - `Infrastructure/Data/ApplicationDbContextExtensions.cs`: the session-version raw `UPDATE` runs in the bumped
    user's scope.
- Test:
  - `src/backend/Tests/Identity/IdentityDirectoryTests.cs`
  - `src/backend/Tests/Identity/ImpersonationScopeTests.cs`
  - `src/backend/Tests/Users/PlatformUserReadsTests.cs`

**Interfaces:**
- Consumes: Task 1's `IDataScopeRunner`, `AcrossTenants()` and `DataScope`.
- Produces: `public interface IIdentityDirectory` with exactly:
  - `Task<bool> IsEmailTakenAsync(string email, int? exceptUserId, CancellationToken ct)`: every tenant, deleted
    accounts included.
  - `Task<bool> IsUserNameTakenAsync(string userName, int? exceptUserId, CancellationToken ct)`
  - `Task<string?> GetPlatformUserDisplayNameAsync(int userId, CancellationToken ct)`: only a user without a
    tenant, otherwise null.

  `IdentityDirectory` also has the Infrastructure-internal
  `Task<ApplicationUser?> FindForSignInAsync(string normalizedUserName, CancellationToken ct)` and
  `Task<ApplicationUser?> FindPlatformUserAsync(int userId, CancellationToken ct)`, used only by `UserAuthService`.
  Every method runs in `runner.InPlatformAsync` and keeps soft-delete, except where the spec says deleted accounts
  count.

- [ ] **Step 1: Write the failing tests**
  - `IdentityDirectoryTests`:
    - `An_email_used_in_another_tenant_is_taken`
    - `An_email_of_a_deleted_account_is_taken`
    - `The_users_own_email_is_not_taken_for_them`
    - `A_platform_users_name_is_found_from_a_tenant_scope`
    - `A_tenant_users_id_gives_no_platform_name`
    - `IIdentityDirectory_has_exactly_its_three_methods` (reflection pin)
  - `ImpersonationScopeTests`:
    - `Impersonation_start_finds_the_target_from_platform`
    - `Impersonation_start_refuses_a_deleted_target`
    - `Exit_returns_the_SuperAdmin_session`
    - `The_banner_names_the_impersonator`
    - `An_impersonated_session_survives_the_security_stamp_check`
  - `PlatformUserReadsTests`, for a `Platform` scope:
    - `SearchUsers_lists_every_tenant`
    - `GetUsersByTenant_lists_the_named_tenant_only`
    - `Last_admin_guard_counts_the_named_tenants_admins`
    - `SuperAdmin_can_reset_a_tenant_users_password`
  - `Login_finds_a_tenant_user_and_keeps_soft_delete`
- [ ] **Step 2: Run, expect failures.** Use `--filter "FullyQualifiedName~Identity|FullyQualifiedName~PlatformUserReads"`.
- [ ] **Step 3: Implement.** Replace each lookup recon-261 §2.6 and §2.2 list with `IIdentityDirectory` (tenant
  requests) or `AcrossTenants()` (platform requests). Leave `IsEmailTakenAsync`'s existing unnamed ignore behaviour
  inside `IdentityDirectory` as named ignores plus `WithDeleted()`.
- [ ] **Step 4: Run the filtered tests, then the whole suite.** Expected: green.
- [ ] **Step 5: Commit.** Message: `🛡️ feat(identity): sign-in, impersonation and the e-mail check name their scope`.

### Task 3: Subscriptions and tenants

**Files:**
- Modify (recon-261 §2.1 #19-#20, §2.4 first row, §6 items 2-5):
  - `Infrastructure/Services/Subscriptions/CachedSubscriptionStatusService.cs`: the database fetch runs in
    `InTenantAsync(tenantId)`.
  - `Application/Subscriptions/Common/SubscriptionQueryExtensions.cs`
  - `SubscriptionLimitService`
  - `GetSubscriptionByTenantQuery`, `GetUsageQuery`
  - `UpdateSubscriptionPlanCommand` (module-in-use guard)
  - the seat-count command
  - `GetAllTenantsQuery`
  - the MASAK switch command (recon names it)
  - `TenantInvoicingService`
- Test:
  - `src/backend/Tests/Subscriptions/SubscriptionStatusScopeTests.cs`
  - the existing `PlanModuleRemovalTests`, `PeriodAmountTests`, `TenantComplianceSwitchTests`,
    `InvoicingSettingsServiceTests` and `TenantInvoicingTests` run unchanged and must stay green.

**Interfaces:**
- Consumes: Task 1.
- Produces: `ForTenant(int tenantId, PeriodIncludeStrategy)` keeps its signature. Callers in `Platform` compose it
  after `AcrossTenants()`.

- [ ] **Step 1: Write the failing tests**
  - `A_platform_caller_never_caches_a_tenant_as_inactive`: fetch the status from `InPlatformAsync`; the cached value
    equals the tenant's real status.
  - `A_job_without_a_scope_never_caches_a_tenant_as_inactive`
  - `GetAllTenants_lists_a_tenant_without_a_subscription_row` (no exception)
  - `Seat_count_cannot_go_below_active_users_from_platform`
  - `Module_in_use_guard_counts_tenants_on_the_plan_from_platform`
- [ ] **Step 2: Run, expect failures.** Use `--filter "FullyQualifiedName~Subscription|FullyQualifiedName~Tenant"`.
- [ ] **Step 3: Implement.** Each handler's `Platform` branch reads through `AcrossTenants()`: the whole handler,
  every query in it, not just the first.
- [ ] **Step 4: Run the filtered tests and the whole suite.** Expected: green.
- [ ] **Step 5: Commit.** Message: `🛡️ fix(subscriptions): the status cache and the platform guards read the tenant they name`.

### Task 4: Platform reads of products, reports, stores and the AI library

**Files:**
- Modify the handlers in recon-261 §2.1 #1-#9 and #11-#17 and §2.3:
  - the four reports and their `SoldLines` / `SoldGoods` helpers;
  - product export, search, delete, bulk delete, restore, permanent delete and empty trash;
  - `GetProductsQuery`, `GetProductByIdQuery` and `GetDeletedProductsQuery`: say what they are open to, and
    `IsOwner` is false for a SuperAdmin;
  - `GetStoresQuery` and `GetStoreByIdQuery`;
  - `GetAiStudioLibraryQuery` and `DownloadAiStudioAssetQuery`;
  - the dashboard statistics;
  - `UserNameExtensions.ResolveAsync` and `DeletedIdsAsync`, which resolve other tenants' names in `Platform` (spec
    §13.4);
  - `SearchProductsQuery`: keeps `IOpenToSuperAdmin` only if a platform screen calls `/api/Products/search` as a
    SuperAdmin (`grep` the Angular `features/platform` and `features/ai-studio` callers); otherwise the marker goes.
    Record which, and why, in the report.
- Fix the comments recon-261 §6.10 lists, in the files touched.
- Test: `src/backend/Tests/Platform/PlatformReadsTests.cs`, one test per request.

**Interfaces:** Consumes Task 1's `AcrossTenants()`.

- [ ] **Step 1: Write the tests.** Two tenants are seeded. A `Platform` caller gets both tenants' rows. A caller naming
  one tenant (`request.TenantId`, `EmptyTrash`) gets only that tenant's. Soft-deleted rows stay hidden unless the
  request is the trash. Names:
  - `TenantReport_covers_every_tenant`
  - `SalesReport_names_other_tenants_sellers`
  - `ProductExport_narrows_to_the_named_tenant`
  - `EmptyTrash_purges_only_the_named_tenant`
  - `AiLibrary_keeps_soft_deleted_variations_hidden`
  - …one per row of recon-261 §2.1 that breaks.

  Under today's filter these pass already. They are the net that must stay green when Task 7 flips the filter.
- [ ] **Step 2: Run them.** Expected: pass.
- [ ] **Step 3: Move each listed read to `AcrossTenants()`.** Fix the three lying markers.
- [ ] **Step 4: Run the platform tests and the whole suite.** Expected: green.
- [ ] **Step 5: Commit.** Message: `🛡️ refactor(platform): every cross-tenant read says so with AcrossTenants`.

### Task 5: Order sync and automatic invoicing run per tenant

**Files:**
- Modify (recon-261 §2.4 *OrderTrackingSyncJob* and *InvoiceAutoIssueJob* rows):
  - `Application/OrderTracking/Sync/OrderTrackingSync.cs`
  - `Infrastructure/Services/OrderTracking/OrderTrackingSettingsStore.cs`
  - `InvoiceAutoIssueRun`, `InvoiceIssuer`, `InvoiceQueries`, `OrderClosureCheck`, `IkasCredentialsReader`
  - `InvoicingSettingsExtensions`
- Test: the existing `OrderTrackingSyncTests` and the invoicing auto-issue tests, plus
  `src/backend/Tests/Tenancy/PerTenantJobTests.cs`.

**Interfaces:** Consumes Task 1's `IDataScopeRunner`.

- [ ] **Step 1: Write the failing tests**
  - `Order_sync_reads_and_writes_only_the_tenant_it_runs_for`: two connected tenants; tenant 2's rows are untouched
    while tenant 1 syncs; no unnamed or named tenant ignore runs inside the per-tenant body, asserted by a
    command-interceptor spy that sees `TenantId = @…` in each statement.
  - `Auto_issue_runs_each_tenant_in_its_own_scope`
- [ ] **Step 2: Run, expect failures.**
- [ ] **Step 3: Implement.**
  - The list of tenants to run is read in `Platform`, as today.
  - Each tenant's work runs `runner.InTenantAsync(tenantId, …)`.
  - Inside it, delete the `IgnoreQueryFilters(...)` and the hand-written `TenantId` predicates the tenant scope now
    covers.
  - Keep explicit `TenantId` on new rows only where the scope would not stamp them.
- [ ] **Step 4: Run the filtered tests and the whole suite.** Expected: green.
- [ ] **Step 5: Commit.** Message: `🛡️ refactor(jobs): order sync and auto-invoicing run in the tenant they serve`.

### Task 6: The remaining background work, anonymous endpoints, streams and unnamed ignores

**Files:**
- Modify (recon-261 §2.4 remaining rows, §2.5, §3.2):
  - `FreezeListRefreshJob`, `FreezeListScreener`, `ComplianceNotifier`, `TenantOwnerNotifier` and
    `TenantSettingsExtensions.IsComplianceEnabledAsync`: per-tenant work in `InTenantAsync`;
    `OpenRelationshipRescan` stays `Platform`.
  - `CreditExpirySweeper`, `CreditWalletService`, `AiStudioJobSweeper`, `QrScanAutoCancelService`: `Platform`
    sweeps with `AcrossTenants()`.
  - `AiStudioJobRunner`: a job runs `InTenantAsync(job.TenantId)`; its asset reads keep soft-deleted rows through
    `WithDeleted()`, as today.
  - `ScanProductQuery`, `GetProductImageQuery`: one named platform lookup resolves the tenant, then the read runs in
    `InTenantAsync`.
  - `Api/Common/PriceScreenStream.cs`: each tick runs `InTenantAsync(tv's tenant)`.
  - `SoftDeleteInterceptor`'s six unnamed ignores; the `DeleteTenant`, `UpdateTenant` and `DeleteStore` commands.
  - `Users.cs`'s `MapIdentityApi`: unmapped only if neither the SPA (`grep -r "identity/" src/angular/src`) nor the
    docs use its routes. Record what was found in the task report.
- Create: `src/backend/Tests/Architecture/TenancyArchitectureTests.cs`
- Test: the existing tests of each file, and the architecture tests.

- [ ] **Step 1: Write the failing tests**
  - `TenancyArchitectureTests`:
    - `Production_code_has_no_unnamed_IgnoreQueryFilters`: scans `src/backend/{Application,Infrastructure,Api}`
      for `IgnoreQueryFilters()`, excluding comments.
    - `Only_IdentityDirectory_opens_a_platform_scope_from_a_tenant_request`: no file under `Application` calls
      `InPlatformAsync`, except the files listed in the test.
  - Per path:
    - `Price_screen_tick_reads_its_own_tenant`
    - `Scan_by_short_code_reads_only_the_owning_tenant`
    - `Ai_job_runs_in_its_tenant`
- [ ] **Step 2: Run, expect failures.**
- [ ] **Step 3: Implement as listed.**
- [ ] **Step 4: Run the whole suite.** Expected: green.
- [ ] **Step 5: Commit.** Message: `🛡️ refactor(tenancy): background work, anonymous reads and streams name their scope`.

### Task 7: The filter fails closed

**Files:**
- Modify:
  - `src/backend/Infrastructure/Data/ModelConfiguration/QueryFilterConventions.cs`: the tenant filter becomes
    `e.TenantId == TenantId`, and `ApplicationUser` uses the same expression on its nullable column. Delete the
    super-admin bypass and its comments.
  - `src/backend/Application/Common/QueryFilters.cs` (doc)
  - `src/backend/Infrastructure/Tenancy/DataScopeHolder.cs`: reading while unset throws
    `InvalidOperationException("No data scope: set it in the request pipeline or run the work through IDataScopeRunner")`.
- Create: `src/backend/Tests/Tenancy/FailClosedFilterTests.cs`
- Fix everything the full suite turns red, in place, as part of this task.

- [ ] **Step 1: Write the failing tests**
  - `Tenant_filter_is_one_equality`: `ToQueryString()` of `Products`, `TrackedOrders` and `Users` in `Tenant(1)`
    contains `[TenantId] = @` and no ` OR `.
  - `A_none_scope_reads_nothing`: for every `DbSet` of an `ITenantEntity` (reflection over
    `IApplicationDbContext`), with two tenants seeded, the count is 0.
  - `Tenant_A_reads_none_of_tenant_B`: the same matrix in `Tenant(1)`; every row read has `TenantId == 1`.
  - `A_platform_scope_without_AcrossTenants_reads_nothing`
  - `Every_background_entry_point_establishes_a_scope`: resolve each registered `BackgroundService`, each recurring
    job type and `DatabaseSeeder`, and run one iteration against the fixture. None throws the no-scope exception.
  - `A_SuperAdmin_profile_loads` and `Users_query_in_platform_sees_platform_users` (the null-semantics case).
- [ ] **Step 2: Run, expect failures.**
- [ ] **Step 3: Implement the two changes, then run the whole suite.** Fix every red test's root cause in the code
  it names, which is a path an earlier task missed, never in the test. List each fix in the task report.
- [ ] **Step 4: Run the whole backend suite, the frontend suite, lint and the build.** Expected: green, 0 skipped.
- [ ] **Step 5: Commit.** Message: `🛡️ fix(tenancy): the filter is one equality, and a tenantless scope reads nothing (#261)`.

### Task 8: Every tenant-owned table carries `TenantId`

**Files:**
- Modify the Domain entities and their configurations for every table reachable from a tenant entity by an owning
  foreign key (spec §8.5). Each becomes an `ITenantEntity`, with a composite foreign key to its parent's
  `(TenantId, Id)` alternate key, as `TrackedOrderLineConfiguration` does it. The counters
  (`ProductCodeCounter`, `SaleDocumentCounter`, `TrackedOrderCounter`) become `ITenantEntity`.
- Create:
  - the migration `TenantOwnedChildTables`, with the backfill as `internal static string BackfillSql(string child, string parent, string fk)`
    and a count guard that `THROW`s before any column becomes `NOT NULL` if a child row's parent is missing;
  - `src/backend/Tests/Tenancy/TenantOwnedTablesTests.cs`;
  - `src/backend/Tests/Tenancy/TenantOwnedChildTablesMigrationTests.cs`.

**Interfaces:** Code that adds a child row stops setting nothing: the scope stamps `TenantId` (Task 1's
interceptor), and EF's composite key propagation fills it from the parent.

- [ ] **Step 1: Write the failing tests**
  - `Every_table_holding_tenant_rows_is_a_tenant_entity`: walk the EF model. Every entity type with a required FK
    chain to an `ITenantEntity` is an `ITenantEntity`, except the spec §8.5 list. The list is the test's literal:
    Identity's role, claim, login and token tables.
  - `Backfill_takes_the_parents_tenant` and `Backfill_refuses_a_row_without_a_parent`: temp tables, the
    `LineChoicesMigrationTests` pattern.
  - `A_child_of_another_tenants_parent_cannot_be_saved`: the composite foreign key refuses it.
  - Task 7's matrix (`Tenant_A_reads_none_of_tenant_B`) now covers the child tables with no change to it. Confirm it
    lists them.
- [ ] **Step 2: Run, expect failures.**
- [ ] **Step 3: Implement the entities, the configurations and the migration.** Apply the migration to
  KuyumSmartTest from a local run only after the whole suite is green.
- [ ] **Step 4: Run the whole suite.** Run `dotnet ef migrations has-pending-model-changes`. Expected: green,
  "No changes".
- [ ] **Step 5: Commit.** Message: `🛡️ feat(tenancy): every tenant-owned table carries TenantId`.

### Task 9: The duplicate rule, bounded

**Files:**
- Modify:
  - `src/backend/Application/OrderTracking/Common/OrderDuplicates.cs`: the rule's data is one query; the pairs come
    from a pure function.
  - its readers: `GetTrackedOrdersQuery`, `ExportTrackedOrdersQuery`, `TrackedOrderReadModel` (`OfAsync`), and
    `GetOrderCustomersQuery` (`DuplicateOwnersAsync`).
- Create:
  - `src/backend/Application/OrderTracking/Common/DuplicatePairs.cs`
  - `src/backend/Tests/OrderTracking/DuplicatePairsTests.cs`
  - `src/backend/Tests/OrderTracking/DuplicateRuleDifferentialTests.cs`
  - `src/backend/Tests/OrderTracking/DuplicatePlanStabilityTests.cs`

**Interfaces:**
- Consumes: Task 7's filter.
- Produces:
  - `internal sealed record DuplicateCandidate(int OrderId, int Number, TrackedOrderStatus Status, DateTimeOffset OrderedAt, string CustomerKey, string ProductName)`
  - `internal static class DuplicatePairs` with
    `public static IReadOnlyDictionary<int, IReadOnlyList<int>> Find(IEnumerable<DuplicateCandidate> rows, int windowDays)`:
    for each order, the other orders it may duplicate.
  - `OrderDuplicates.CandidatesAsync(IApplicationDbContext context, IReadOnlyCollection<string>? customerKeys, CancellationToken ct)`:
    - the tenant's counting orders (`OrderDuplicates.Counts`) whose `CustomerKey` is held by two or more counting
      orders, joined to their pieces' `ProductName`;
    - `customerKeys` narrows it for a page;
    - the SQL shape is the spec §3 winner: `CustomerKey IN (SELECT … GROUP BY … HAVING COUNT(*) > 1)`.
  - `FlaggedIdsAsync`, `OfAsync` and the customers' owners keep their signatures and read through
    `CandidatesAsync` + `DuplicatePairs.Find`. `Pairs(...)` and `DuplicatePair` are deleted.

- [ ] **Step 1: Write the failing tests**
  - `DuplicatePairsTests` (pure):
    - `Same_customer_same_product_within_window_pairs_both_ways`
    - `Exact_window_edge_is_inside`
    - `One_day_past_the_window_is_outside`
    - `Two_pieces_of_one_product_in_one_order_do_not_pair_the_order_with_itself`
    - `Equal_OrderedAt_pairs`
    - `Product_name_compares_case_insensitively_under_tr_TR` (`"İnci Kolye"` vs `"inci kolye"` pair; the dotless
      `ı` does not equal `i`)
    - `Customer_key_compares_ordinally`
  - `DuplicateRuleDifferentialTests` (SQL fixture): seeds two tenants with every case, including cancelled, returned,
    dismissed, resend and repair orders. It keeps today's `Pairs` SQL as a private copy inside the test and asserts
    `FlaggedIdsAsync` returns its exact set.
  - `DuplicatePlanStabilityTests` (SQL fixture):
    - seeds tenant 1 (9 orders) and tenant 2 (5,000 orders shaped as the spec §3 spike: 4 % repeat customers, 1.09
      pieces per order);
    - runs `FlaggedIdsAsync` for tenant 1, then for tenant 2, collecting logical reads with a `SET STATISTICS IO ON`
      command interceptor;
    - frees the plan cache (`DBCC FREEPROCCACHE`, the container is ours) and runs tenant 2 first;
    - asserts the first figure ≤ 2 × the second. It must fail on the old SQL. Run it once against a temporary
      copy of the old `Pairs` to see it fail, and record that run in the report.
- [ ] **Step 2: Run, expect failures.**
- [ ] **Step 3: Implement.** In-memory comparisons:
  - `CustomerKey` with `StringComparer.Ordinal`;
  - `ProductName` with `StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: true)`;
  - one entry per (order, product).
- [ ] **Step 4: Run the order-tracking tests and the whole suite.** Expected: green. The badge-equals-list test
  (existing) stays green.
- [ ] **Step 5: Commit.** Message: `🛡️ fix(order-tracking): the duplicate rule reads the tenant's repeat customers, whoever compiled its plan`.

### Task 10: Count duplicates only when they can change

**Files:**
- Modify:
  - `src/backend/Application/OrderTracking/Common/OrdersChanged.cs`: add `bool DuplicatesMayChange`.
  - `src/backend/Infrastructure/Data/Interceptors/OrderChangeInterceptor.cs`
  - `SetVariantMappingCommand`: its manual publish passes false.
  - the SSE payload's schema registration, done the way `OrderArrival` reaches the generated client (find it, do
    the same, regenerate).
  - `src/angular/src/app/core/services/notification-manager.ts`: `orderChanges$` carries the payload.
  - `src/angular/src/app/core/services/order-duplicate-alerts.ts`
  - `src/angular/src/app/features/order-tracking/order-list/order-list.ts`: `reloadOrders()`.
- Test:
  - `src/backend/Tests/OrderTracking/OrderChangesTests.cs` (extend)
  - `src/angular/src/app/core/services/order-duplicate-alerts.spec.ts`

**Interfaces:** `OrdersChanged(IReadOnlyList<int> OrderIds, bool DuplicatesMayChange)`.

- [ ] **Step 1: Write the failing tests**
  - Backend:
    - `A_stage_change_publishes_no_duplicate_change`
    - `A_cancel_publishes_a_duplicate_change`
    - `A_dismissal_publishes_a_duplicate_change`
    - `An_edit_of_customer_date_or_pieces_publishes_a_duplicate_change`
    - `A_piece_choice_change_publishes_no_duplicate_change`
    - `A_mapping_move_publishes_no_duplicate_change`
  - Frontend:
    - `counts_on_start`
    - `counts_on_an_arrival`
    - `counts_on_a_resync`
    - `counts_on_a_change_that_may_change_duplicates`
    - `does_not_count_on_a_change_that_cannot`
- [ ] **Step 2: Run both suites, expect failures.**
- [ ] **Step 3: Implement.** Before removing `duplicateAlerts.refresh()` from `reloadOrders()`, confirm the author's
  own stream receives its change: an integration test or a reading of `OrderChangeBus.Publish` showing it fans out
  to every subscriber of the tenant. If it doesn't, keep the call for duplicate-relevant saves only.
- [ ] **Step 4: Run the backend suite, the frontend suite (`TZ=UTC`), lint and the build.**
- [ ] **Step 5: Commit.** Message: `🛡️ perf(order-tracking): the duplicate count runs only when duplicates can change`.

### Task 11: The index audit (#239)

**Files:**
- Modify: `src/backend/Infrastructure/Data/ModelConfiguration/EntityIndexConventions.cs`.
  - A primary key leading with `TenantId` counts as covering.
  - Delete the automatic `IsDeleted` rule.
  - Delete the contrary comment in `AiStudioInspirationFavoriteConfiguration.cs:26-28`.
- Create:
  - `tools/index-usage/index-usage.py` and `tools/index-usage/README.md`. These are the scratchpad's `qs/usage.py`
    plus the download query, made a tool: it reads the connection from `src/backend/Api/.env` (Prod or Test,
    argument), downloads the Query Store plans read-only in UTF-8, joins them to `sys.indexes`, and writes
    `index-usage.csv`.
  - the migration `IndexAudit`, after Task 8's.
  - `src/backend/Tests/Data/EntityIndexConventionTests.cs`.

- [ ] **Step 1: Write the failing tests**
  - `A_primary_key_leading_with_TenantId_gets_no_extra_TenantId_index`
  - `No_automatic_IsDeleted_index`
  - `AiStudioInspirationFavorites_has_no_TenantId_index`
- [ ] **Step 2: Run, expect failures.**
- [ ] **Step 3: Run the tool against PROD (read-only) and decide the drops.** A drop needs all five spec §9.5
  conditions. Use `recon-239.md` §2-§5 for the static half and the CSV for the PROD half.
  - For the three `IsDeleted` indexes PROD read (`Products`, `Tenants`, `AiStudioAssets`): pull their statements'
    text from Query Store, replay each on KuyumSmartTest with `SET STATISTICS IO ON` before and after a trial drop
    inside a transaction that is rolled back, and drop only if none reads more.
  - Write the decision table (index, each of the five conditions, verdict) into the task report and into the
    migration's summary comment.
- [ ] **Step 4: Implement the convention change and the migration, then run the whole suite.** Run
  `has-pending-model-changes`. Expected: green, "No changes".
- [ ] **Step 5: Commit.** Message: `🛡️ perf(db): the index convention stops adding redundant indexes, and the unread ones go (#239)`.

### Task 12: Docs

**Files:**
- Modify:
  - `.claude/rules/backend.md`: the data scope, `AcrossTenants()`, no unnamed ignores, adding a tenant table (it
    carries `TenantId` and a composite FK), and the sweep line that names `BusinessMetricsService`.
  - `.claude/CLAUDE.md`: the "Never trust a client-supplied tenant ID" paragraph, which says what `ICurrentUser`
    is for and what the scope is for.
  - `docs/order-tracking/ORDER-TRACKING.md`: the duplicate rule's shape and the recount events.
  - `.claude/skills/update-reference` table: add the new doc.
- Create: `docs/platform/TENANT-ISOLATION.md`, written to the update-reference rules: how the parts fit, the rules
  that bind many files, the traps, and the decision not built: RLS, with the spec's §8.2 design pointed to rather
  than copied.

- [ ] **Step 1:** Run the update-reference skill's procedure over the branch's diff.
- [ ] **Step 2:** Check that every name and path written exists (`grep`).
- [ ] **Step 3:** Draft the outcome comments for issues #261 and #239 into the task report. They are posted only
  with the user's go.
- [ ] **Step 4: Commit.** Message: `🛡️ docs(tenancy): the data scope, AcrossTenants and the tenant-owned tables`.
