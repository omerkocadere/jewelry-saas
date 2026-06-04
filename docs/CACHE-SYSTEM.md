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

| Tag constant             | Value                        | Scope                                                                                  |
| ------------------------ | ---------------------------- | -------------------------------------------------------------------------------------- |
| `All`                    | `"all"`                      | Global — every cached entry receives this; use to clear the entire cache               |
| `Categories`             | `"categories"`               | Global, language-aware key                                                             |
| `Dashboard`              | `"dashboard"`                | Global, SuperAdmin only, 5-min TTL (TTL-bounded staleness, no write-side invalidation) |
| `InventoryStocks`        | `"inventory-stocks"`         | Tenant-scoped — inventory scan list, scan report, active QR scans                      |
| `LabelDefaults`          | `"label-defaults"`           | Tenant-scoped                                                                          |
| `Stores`                 | `"stores"`                   | Tenant-scoped                                                                          |
| `TenantCategorySettings` | `"tenant-category-settings"` | Tenant-scoped                                                                          |
| `TenantReport`           | `"tenant-report"`            | Tenant-scoped                                                                          |
| `Tenants`                | `"tenants"`                  | Global, SuperAdmin autocomplete                                                        |
| `TransferRequests`       | `"transfer-requests"`        | Tenant-scoped — transfer request list and detail                                       |

---

## Cached Queries

| Query                            | Tag(s)                   | Scope  | TTL       | Notes                                                        |
| -------------------------------- | ------------------------ | ------ | --------- | ------------------------------------------------------------ |
| `GetTenantReportQuery`           | `TenantReport`           | Tenant | 30 min    | Key varies by optional `StoreId` param                       |
| `GetDashboardStatisticsQuery`    | `Dashboard`              | Global | **5 min** | SuperAdmin only; TTL-only freshness, no command invalidation |
| `GetStoresQuery`                 | `Stores`                 | Tenant | 30 min    |                                                              |
| `GetCategoriesQuery`             | `Categories`             | Global | 30 min    | Key includes 2-letter UI language code                       |
| `GetTenantCategorySettingsQuery` | `TenantCategorySettings` | Tenant | 30 min    |                                                              |
| `GetTenantLabelDefaultsQuery`    | `LabelDefaults`          | Tenant | 30 min    |                                                              |
| `SearchTenantsQuery`             | `Tenants`                | Global | 30 min    | Manual pattern — see below                                   |
| `GetTransferRequestsQuery`       | `TransferRequests`       | Tenant | **5 min** | Key includes all filter params; StockOfficer auto-scoped to own store |

---

## Invalidation Rules

When writing a new command, pick the tags for all queries whose cached data would be affected by the mutation.

### Entity → tag mapping

| Entity mutated                                                                                                               | Tags to invalidate       |
| ---------------------------------------------------------------------------------------------------------------------------- | ------------------------ |
| Product (state, metadata, purity)                                                                                            | `TenantReport`           |
| Store (create, rename, delete)                                                                                               | `Stores`, `TenantReport` |
| Category _(no mutation commands currently)_                                                                                  | `Categories`             |
| Tenant (metadata)                                                                                                            | `Tenants`                |
| Tenant label defaults                                                                                                        | `LabelDefaults`          |
| Tenant category settings                                                                                                     | `TenantCategorySettings` |
| InventoryStock (QR scan lifecycle: Start/Join/RegisterItem/Finalize/Cancel; also `QrScanAutoCancelService` background sweep) | `InventoryStocks`        |
| TransferRequest (create, approve, reject)                                                                                     | `TransferRequests`, `TenantReport` |

**Why `TenantReport` on store mutations?** The report caches `StoreDistribution` (names, product counts) and a `TotalStores` count — both are stale after any store write.

**Why `Dashboard` is not in the table:** Dashboard uses a 5-min TTL as its freshness bound. Coupling every product/store/tenant mutation to a SuperAdmin-only global tag would add noise across all tenant pipelines. Staleness is by design.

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

This query does not implement `ICacheableQuery`. Instead it injects `ICacheService` directly and caches the full tenant list under key `"tenants:all"` with tag `CacheTags.Tenants`. Filtering happens in-memory. The `Tenants` tag is invalidated by `UpdateTenantCommand` and `DeleteTenantCommand` via `ICacheInvalidating`.

> **Trap:** Any future `CreateTenantCommand` **must** implement `ICacheInvalidating` with `[CacheTags.Tenants]`. Without it, new tenants will be invisible in autocomplete until the cache expires.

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

_Last updated: April 2026_
