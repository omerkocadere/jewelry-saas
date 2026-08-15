# Cache System — Reference

## Architecture

**HybridCache (.NET 10):** L1 in-memory + L2 distributed (Redis). L1 TTL is capped at 10 min by the wrapper; default L2 TTL is 30 min unless a query overrides it.

**MediatR pipeline position:**

- Position 6 — `CachingBehaviour` (reads, `ICacheableQuery`)
- Position 7 — `CacheInvalidationBehaviour` (writes, `ICacheInvalidating`)

Invalidation is **best-effort**: failures are logged but never bubble up to the caller. Results are cached only on success — failed `Result` values are never stored.

---

## Tenant Isolation

For any request that implements `ITenantScoped`, both behaviours auto-prefix the cache key and all tags with `"t:{tenantId}:"`.

- A store command invalidating `[CacheTags.Stores]` actually emits `t:42:stores` — it never touches the raw `stores` tag (which no live cache entry is ever tagged with).
- `CacheTags.ForTenant(tenantId, tag)` produces the same prefix and is used by the three handlers that manage their own cache keys (see Manual Pattern below).
- **Cross-scope constraint:** A tenant-scoped command cannot invalidate a global cache entry via `ICacheInvalidating`. Use `ICacheService.RemoveByTagAsync(tag)` directly in the handler for cross-scope cases.

**`CacheTags.All` exception:** The behaviour adds `"all"` to every stored entry without tenant-prefixing. If you include `CacheTags.All` in a tenant-scoped command's `InvalidationTags`, the pipeline would prefix it to `t:42:all` — which matches nothing and silently does nothing. To flush the entire cache, call `ICacheService.RemoveByTagAsync(CacheTags.All)` directly from the handler.

**Defense-in-depth:** Both behaviours skip entirely if `ITenantScoped && TenantId == null` (SuperAdmin context). This prevents accidentally emitting global invalidations from tenant commands.

---

## Tag Registry

All tags live in `Application/Common/CacheTags.cs`.

Order below mirrors `CacheTags.cs`. **12 tags.**

| Tag constant             | Value                        | Scope / notes                                                                          |
| ------------------------ | ---------------------------- | -------------------------------------------------------------------------------------- |
| `All`                    | `"all"`                      | Global — every cached entry receives this; use to clear the entire cache               |
| `Categories`             | `"categories"`               | Global, language-aware key; **reader-only** (TTL, no write-side invalidation)          |
| `Stores`                 | `"stores"`                   | Tenant-scoped                                                                          |
| `TenantCategorySettings` | `"tenant-category-settings"` | Tenant-scoped                                                                          |
| `TenantReport`           | `"tenant-report"`            | Tenant-scoped                                                                          |
| `SalesReport`            | `"sales-report"`             | Tenant-scoped — split from `TenantReport` on purpose, see below                        |
| `Tenants`                | `"tenants"`                  | Global, SuperAdmin autocomplete (**manual** cache — see below)                          |
| `Dashboard`              | `"dashboard"`                | Global, SuperAdmin only, 5-min TTL; **reader-only** (no write-side invalidation)        |
| `TenantSettings`         | `"tenant-settings"`          | Tenant-scoped — currency, label defaults, allow-public-products                        |
| `SubscriptionPlans`      | `"subscription-plans"`       | Global — subscription plan catalog                                                     |
| `CreditPackages`         | `"credit-packages"`          | Global, SuperAdmin-managed; **reader-only** (no mutation command yet — TTL only)        |
| `AiStudioDirections`     | `"ai-studio-directions"`     | Global — AI Studio creative direction catalog (seed + SuperAdmin CRUD)                 |
| `SubscriptionStatus`     | `"subscription-status"`      | Per-tenant key, **manual** cache outside the pipeline — see below                       |

---

## Cached Queries

**10 pipeline (`ICacheableQuery`) queries + 2 manual caches** (`SearchTenantsQuery`, and `CachedSubscriptionStatusService` — a service, not a query; see Manual patterns below).

| Query                          | Tag(s)                   | Scope  | TTL            | Notes                                                        |
| ------------------------------ | ------------------------ | ------ | -------------- | ------------------------------------------------------------ |
| `GetTenantReportQuery`         | `TenantReport`           | Tenant | 30 min         | Key varies by optional `StoreId` param                       |
| `GetSalesReportQuery`          | `SalesReport`            | Tenant | **15 min**     | Key varies by optional `StoreId` param; eight `GROUP BY` round trips (seven when a store filter is set) |
| `GetStoresQuery`               | `Stores`                 | Tenant | 30 min         |                                                              |
| `GetTenantSettingsQuery`       | `TenantSettings`         | Tenant | 30 min         | Currency + label defaults + allow-public flag                |
| `GetTenantCategorySettings`    | `TenantCategorySettings` | Tenant | 30 min         |                                                              |
| `GetCategoriesQuery`           | `Categories`             | Global | 30 min         | Key includes 2-letter UI language; reader-only               |
| `GetDashboardStatisticsQuery`  | `Dashboard`              | Global | **5 min**      | SuperAdmin only; TTL-only, no command invalidation           |
| `GetAllSubscriptionPlansQuery` | `SubscriptionPlans`      | Global | **1 h**        | Key = `active`/`all`                                         |
| `GetCreditPackagesQuery`       | `CreditPackages`         | Global | 30 min         | Key includes `ActiveOnly`; reader-only (no mutation cmd yet) |
| `GetCreativeDirectionsQuery`   | `AiStudioDirections`     | Global | **≤ midnight** | Key = `ActiveOnly:Language`; TTL bound to signed-URL expiry  |
| `SearchTenantsQuery`           | `Tenants`                | Global | 30 min         | **Manual** pattern — see below                               |

---

## Invalidation Rules

When writing a new command, pick the tags for all queries whose cached data would be affected by the mutation.

### Entity → tag mapping

| Entity / action mutated                                                                         | Tags to invalidate       |
| ----------------------------------------------------------------------------------------------- | ------------------------ |
| Product **create** (`CreateProduct`)                                                            | `TenantReport`           |
| Product trash / restore (`DeleteProduct`, `BulkDeleteProducts`, `RestoreProduct`)               | `TenantReport`           |
| Product update, mark sold/available, bulk move to store                                          | `TenantReport`, `SalesReport` |
| Product **purge** (`EmptyTrash`, `BulkPermanentDelete`)                                          | `TenantReport`, `SalesReport` |
| Store (create)                                                                                   | `Stores`, `TenantReport` |
| Store (rename, delete)                                                                           | `Stores`, `TenantReport`, `SalesReport` |
| Category _(no mutation commands currently)_                                                     | `Categories`             |
| Tenant metadata (create, update, delete)                                                        | `Tenants`                |
| Tenant settings (currency, label defaults, allow-public products)                               | `TenantSettings`         |
| Tenant category settings (update, remove)                                                       | `TenantCategorySettings` |
| Subscription plan (create, update, set-active)                                                  | `SubscriptionPlans`      |
| AI Studio creative direction (create, update, set-active, upload/remove thumbnail)              | `AiStudioDirections`     |
| AI Studio asset → product link (`LinkAiStudioAssetToProduct`)                                    | `TenantReport`           |
| InventoryStock scan **close** (`FinalizeQrScan`) — Found/Missing/Surplus counts feed the report | `TenantReport`           |
| TransferRequest **approve/reject** (`ReviewTransferRequest`)                                     | `TenantReport`, `SalesReport` |
| TransferRequest **cancel** (`CancelTransferRequest`)                                             | `TenantReport`           |

**Why `TenantReport` on store mutations?** The report caches `StoreDistribution` (names, product counts) and a `TotalStores` count — both are stale after any store write.

**Why `SalesReport` is a separate tag.** Correctness never required it: the nine commands that can move a sold row already carried `TenantReport`. The reason is traffic. The tenant dashboard is now the TenantAdmin's landing page, and `TenantReport` is also dropped by `CreateProduct` — so a jeweler entering stock all afternoon would keep re-running the sales report's eight `GROUP BY` queries on every page load. Splitting the tag lets stock entry invalidate the inventory half while the sales half stays warm.

Which commands carry it follows from one rule: `GetSalesReportQuery` filters on `SoldAt`, not on `State`. So a command that only moves `State` — trash, restore, bulk delete — cannot change the answer and does **not** take the tag, while a command that removes the row outright (purge) or rewrites `StoreId`, `CategoryId`, weight or purity does. `CreateProduct` never takes it: a new product is never already sold, and that exclusion is the whole point of the split.

> **The same rule placed the daily *intake* series.** `TenantReportDto.DailyAdded` groups on
> `Created`, so it is an inventory fact and belongs to the half stock entry already invalidates.
> On the sales response it would have made every product a jeweler enters drop the sales report too —
> exactly the cold-cache problem this split exists to prevent.

**Neither report's freshness rests on its TTL**: every sale drops both tags. What the TTL bounds is
how often a *quiet* tenant recomputes. The cost of that recompute is why both report predicates now
seek covering indexes on `Products` — measured before/after in `PROJECT-PLAN-REFERENCE.md`.

**Why `Dashboard` is not in the table:** Dashboard uses a 5-min TTL as its freshness bound. Coupling every product/store/tenant mutation to a SuperAdmin-only global tag would add noise across all tenant pipelines. Staleness is by design.

**Reader-only tags:** `Categories`, `Dashboard`, and `CreditPackages` are cached but have **no** write-side invalidation — their data is seed/config or a periodic snapshot, so TTL expiry is the only refresh. If a mutation command is ever added for any of them (e.g. a credit-package admin screen), it must invalidate the matching tag, or edits stay stale until the TTL lapses.

**Why the other QR scan commands invalidate nothing:** `StartQrScan`, `JoinQrScan`, `RegisterQrScanItem`, and `CancelQrScan` mutate a _live_ scan session, which nothing caches — scan reads (`GetQrScanLiveQuery` et al.) go straight to the DB and push updates over SSE. Only closing a scan (`FinalizeQrScan`) produces report-affecting counts, so it alone invalidates `TenantReport`. (There is intentionally no `InventoryStocks` cache tag: a live, real-time-updated session is a poor caching candidate.)

### Standard pattern (`ICacheInvalidating`)

Most tenant-scoped commands implement `ICacheInvalidating` directly on the command record:

```csharp
public sealed record CreateStoreCommand(...) : ICommand<int>, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags =>
        [CacheTags.Stores, CacheTags.TenantReport];
}
```

The pipeline handles prefixing and calling `RemoveByTagAsync` after a successful result.

### Manual pattern (SuperAdmin cross-tenant commands)

`CacheInvalidationBehaviour` skips when `ITenantScoped && TenantId == null`. SuperAdmin commands that operate across tenants (e.g., bulk trash operations) must inject `ICacheService` and call `ForTenant(tenantId, tag)` directly, once per affected tenant:

```csharp
await cacheService.RemoveByTagAsync(CacheTags.ForTenant(tenantId, CacheTags.TenantReport), ct);
```

This is intentional — the pipeline cannot discover which tenants are affected; the handler has that context from the loaded entities.

### Manual pattern (`SearchTenantsQuery`)

This query does not implement `ICacheableQuery`. Instead it injects `ICacheService` directly and caches the full tenant list under key `"tenants:all"` with tag `CacheTags.Tenants`. Filtering happens in-memory. The `Tenants` tag is invalidated by `CreateTenantCommand`, `RegisterUserCommand`, `UpdateTenantCommand`, and `DeleteTenantCommand` via `ICacheInvalidating` (both `CreateTenantCommand` and `RegisterUserCommand` add a tenant through `TenantProvisioningService`).

> **Trap (resolved 2026-07-22):** `CreateTenantCommand` implements `ICacheInvalidating` with `[CacheTags.Tenants]` as required. Any future tenant-mutating command must do the same — without it, changes are invisible in autocomplete until the cache expires.

### Manual pattern (`SubscriptionStatus`)

Subscription status is cached by `CachedSubscriptionStatusService` (Infrastructure), **not** through the MediatR pipeline — it is a plain `ISubscriptionStatusService`, called directly by `ModuleGateBehaviour` and `SubscriptionStatusMiddleware`, never via `mediator.Send` (so it can never be an `ICacheableQuery`). It uses `HybridCache` with a per-tenant key `subscription:status:{tenantId}` and a **dynamic TTL bound to the next UTC midnight** (capped at 24 h), because status transitions (Active → Overdue → Suspended) happen at date boundaries and must be picked up without an event. Invalidation is event-driven via `InvalidateCacheAsync(tenantId)` on payment/plan changes; a plan edit (`UpdateSubscriptionPlanCommand`) fans the notification out to every tenant bound to that plan. The `SubscriptionStatus` (+ `All`) tags are attached so a SuperAdmin bulk clear also drops it.

---

## Adding a New Cacheable Query

1. Implement `ICacheableQuery, ITenantScoped` (or just `ICacheableQuery` for global).
2. Pick or add a tag constant in `CacheTags.cs`.
3. Return the tag from `ICacheableQuery.Tags`.
4. If the query result varies by parameters, override `CacheKey` to include them:
   ```csharp
   string ICacheableQuery.CacheKey => $"{nameof(GetFooQuery)}:{Param1}:{Param2}";
   ```
   The default is the class name — correct only for parameter-less queries. Sharing a single cache key across distinct parameter combinations produces silent data corruption.
5. Audit every command that mutates the aggregate — add the new tag to its `InvalidationTags`.

## Adding a New Command

1. Identify which cached queries would be stale after this command succeeds (use the mapping table above).
2. Implement `ICacheInvalidating` on the command record and list the affected tags.
3. If this is a SuperAdmin cross-tenant command, use the manual `ICacheService` pattern instead.

---

## L1 Staleness Warning

`RemoveByTagAsync` invalidates L2 (distributed) immediately. L1 (in-process) on other server instances stays stale until its natural TTL (capped at 10 min). In single-instance deployments this is invisible; in multi-instance it means up to 10 min of L1 lag after a write.

---

_Last updated: August 2026_
