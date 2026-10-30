# Cache System

**HybridCache** — L1 in-memory (≤10 min); L2 distributed (30 min default) only once an `IDistributedCache`
such as Redis is registered, and none is today. Two MediatR
behaviours: `CachingBehaviour` (position 7, `ICacheableQuery`) and `CacheInvalidationBehaviour`
(position 8, `ICacheInvalidating`).

Invalidation is best-effort — logged, never bubbled. Only successful `Result`s are cached.

## Tenant isolation

`ITenantScoped` requests get key and tags prefixed `t:{tenantId}:` automatically, with the data scope's tenant,
not the session's: they differ for a TV's board and in a runner's scope.
`CacheTags.ForTenant(tenantId, tag)` produces the same prefix for handlers managing their own keys.

| Situation                                             | What happens                                | Do instead                                             |
| ----------------------------------------------------- | ------------------------------------------- | ------------------------------------------------------ |
| Tenant-scoped command invalidating a **global** entry | The prefix makes it miss                    | `ICacheService.RemoveByTagAsync(tag)` in the handler    |
| `CacheTags.All` in tenant-scoped `InvalidationTags`   | Prefixed to `t:42:all` — matches nothing    | `ICacheService.RemoveByTagAsync(CacheTags.All)` directly |
| `ITenantScoped` + `IOpenToSuperAdmin`, a scope with no tenant (SuperAdmin) | Both behaviours skip entirely | The manual pattern below                                |

`All` is attached to every entry **without** a prefix, which is why it can't go through the pipeline.

## Tags

`Application/Common/CacheTags.cs` — **18 tags**, in file order.

| Tag                      | Scope  | Notes                                          |
| ------------------------ | ------ | ---------------------------------------------- |
| `All`                    | Global | On every entry; clears the whole cache         |
| `Categories`             | Global | Language-aware key · reader-only               |
| `GoldCoins`              | Global | Mint specifications (weight, fineness, catalog has) · reader-only |
| `Stores`                 | Tenant |                                                |
| `TenantCategorySettings` | Tenant |                                                |
| `TenantReport`           | Tenant |                                                |
| `SalesReport`            | Tenant | Split from `TenantReport` — see below          |
| `ProfitReport`           | Tenant | Reads `SaleDocuments` and its lines directly, not `Products.Sold*` |
| `BankAccounts`           | Tenant | Read on every POS load                         |
| `CardCommissions`        | Tenant | Read on every card line                        |
| `Tenants`                | Global | SuperAdmin autocomplete · **manual**           |
| `Dashboard`              | Global | SuperAdmin · 5 min · reader-only               |
| `TenantSettings`         | Tenant |                                                |
| `SubscriptionPlans`      | Global |                                                |
| `CreditPackages`         | Global | Reader-only                                    |
| `AiStudioDirections`     | Global |                                                |
| `SubscriptionStatus`     | Tenant | **Manual**, outside the pipeline               |
| `PriceScreens`           | Tenant | A TV's board config · **manual** reader        |

**Reader-only** = no write-side invalidation; TTL is the only refresh. Add a mutation command for one and
it must invalidate the tag, or edits stay stale.

## Cached queries

| Query                          | Tag                      | TTL        | Key varies by        |
| ------------------------------ | ------------------------ | ---------- | -------------------- |
| `GetTenantReportQuery`         | `TenantReport`           | 30 min     | `StoreId`            |
| `GetSalesReportQuery`          | `SalesReport`            | **15 min** | `StoreId:AsOf`       |
| `GetProfitReportQuery`         | `ProfitReport`           | **15 min** | `From:To:VaultId:StoreId` |
| `GetStoresQuery`               | `Stores`                 | 30 min     | —                    |
| `GetTenantSettingsQuery`       | `TenantSettings`         | 30 min     | —                    |
| `GetTenantCategorySettings`    | `TenantCategorySettings` | 30 min     | —                    |
| `GetCategoriesQuery`           | `Categories`             | 30 min     | UI language          |
| `GetGoldCoinsQuery`            | `GoldCoins`              | 30 min     | — · codes, not names |
| `GetDashboardStatisticsQuery`  | `Dashboard`              | **5 min**  | —                    |
| `GetAllSubscriptionPlansQuery` | `SubscriptionPlans`      | **1 h**    | `active`/`all`       |
| `GetCreditPackagesQuery`       | `CreditPackages`         | 30 min     | `ActiveOnly`         |
| `GetCreativeDirectionsQuery`   | `AiStudioDirections`     | **≤ midnight** | `ActiveOnly:Language` — bound to signed-URL expiry |
| `SearchTenantsQuery`           | `Tenants`                | 30 min     | manual pattern       |

## Invalidation

| Mutation                                                 | Tags                                    |
| -------------------------------------------------------- | --------------------------------------- |
| Product create                                            | `TenantReport`                          |
| Product trash / restore / bulk delete                     | `TenantReport`                          |
| Product update, mark sold/available, bulk move to store   | `TenantReport`, `SalesReport`           |
| Product purge (`EmptyTrash`, `BulkPermanentDelete`)       | `TenantReport`, `SalesReport`           |
| Sale complete / cancel                                     | `SalesReport`, `TenantReport`, `ProfitReport` |
| Store create                                              | `Stores`, `TenantReport`                |
| Store rename / delete                                     | `Stores`, `TenantReport`, `SalesReport` (delete also `PriceScreens`) |
| Tenant metadata                                           | `Tenants`                               |
| Tenant settings                                           | `TenantSettings`                        |
| Tenant currency                                           | `TenantSettings`, `SalesReport`         |
| Tenant category settings                                  | `TenantCategorySettings`                |
| Subscription plan                                         | `SubscriptionPlans`                     |
| AI Studio direction (set-active, thumbnail)               | `AiStudioDirections`                    |
| AI Studio asset → product link                            | `TenantReport`                          |
| QR scan close (`FinalizeQrScan`)                          | `TenantReport`                          |
| TransferRequest approve / reject                          | `TenantReport`, `SalesReport`           |
| TransferRequest cancel                                    | `TenantReport`                          |
| Price screen pair / edit / delete, tenant logo            | `PriceScreens`                          |
| Price-screen currency consent                             | `TenantSettings`, `PriceScreens`        |

**Why `SalesReport` is separate.** Traffic, not correctness. The dashboard is the TenantAdmin's landing
page and `CreateProduct` drops `TenantReport`, so stock entry would re-run the sales report's seven
`GROUP BY` queries on every load. The split keeps the sales half warm.

**Which commands carry it** follows from `GetSalesReportQuery` reading the lines of completed fişler:

- Completes or cancels a fiş → **tag**: the only two ways a sale comes to be or stops being one.
- Changes the tenant's currency → **tag**: the report's revenue is summed in it.
- Edits a product card → **tag**: a sold piece's category is read off its card.
- Renames or deletes a store → **tag**: its name labels a row.
- Trash, restore, purge, a move between stores → the report no longer reads anything they change. The
  tag some of them still carry costs one early rebuild and is not what keeps the report right.
- `CreateProduct` → never; a new product is never already sold.

The same rule puts the daily intake series (`DailyAdded`, grouped on `Created`) on the inventory half.

**Not in the table:** `Dashboard` uses its 5-min TTL as the freshness bound — coupling every tenant
mutation to a SuperAdmin-only global tag is noise. QR commands other than `FinalizeQrScan` mutate a live
session that nothing caches; there is deliberately no `InventoryStocks` tag. **The valuation sheet
(`GetValuationSettingsQuery` — gold, coin and silver bar rates) is not cached either** — a handful of rows,
admin-only, read by the Değerleme Ayarları screen on load rather than on every fiş line. No drawer figure is cached:
`VaultSummaryDto` and every Kasa Hareketleri page are live reads, because a stale one is one a seller
acts on.

## Patterns

**Standard** — `ICacheInvalidating` on the command record; the pipeline prefixes and calls
`RemoveByTagAsync` after success:

```csharp
public sealed record CreateStoreCommand(...) : ICommand<int>, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags =>
        [CacheTags.Stores, CacheTags.TenantReport];
}
```

**Manual — SuperAdmin cross-tenant.** The behaviour skips a scope with no tenant, so inject `ICacheService`
and call once per affected tenant. The pipeline can't discover which tenants are affected; the handler can.

```csharp
await cacheService.RemoveByTagAsync(CacheTags.ForTenant(tenantId, CacheTags.TenantReport), ct);
```

**Manual — `SearchTenantsQuery`.** Caches the full list under `"tenants:all"`, filters in memory.
Invalidated by `CreateTenant`, `RegisterUser`, `UpdateTenant`, `DeleteTenant`. **Any future
tenant-mutating command must add the tag** or changes stay invisible in autocomplete.

**Manual — price boards.** A board's stream — a TV's or the app's — ticks in a scope of its own, so
its reads key themselves (`CacheTags.ForTenant`). `PriceScreenSheet` holds two halves for 10 min each:
the tenant's (`price-board-tenant`: name, logo, currency, the currency notice — tagged `PriceScreens` and
`TenantSettings`), shared by every board of the tenant, and each screen's own (`price-screen:{id}` — tagged
`PriceScreens` and `Stores`), so an owner's edit, the logo, the currency switch or a store rename reaches
every board at once. `PriceScreenQuotes` holds a tenant's quotes for 10 s — cleanup only —
under a versioned key, not a tag: see § Versioned keys.

**Manual — `SubscriptionStatus`.** `CachedSubscriptionStatusService` (Infrastructure), called directly by
`ModuleGateEndpointFilter` (the per-endpoint-group module gate) and `SubscriptionStatusMiddleware` — never via `mediator.Send`, so it can't be an
`ICacheableQuery`. Key `subscription:status:{tenantId}`, TTL **bound to the next UTC midnight** (≤24 h)
because status transitions happen at date boundaries with no event. Invalidated via
`InvalidateCacheAsync(tenantId)`; a plan edit fans out to every tenant on that plan.

## Versioned keys

Three caches never invalidate by tag — they key on a version instead, and a save or a new row makes a
new key rather than clearing the old one:

| Cache | Key | Version moves on | TTL |
| --- | --- | --- | --- |
| Rate copy (`ExchangeRateService`) | `exchange-rate-snapshot:{RateFeed.Version}` | `RateFeedWatcher` sees a newer `Id` on `ExchangeRates` (polled every 1 s) | 5 s — fallback for when the watcher isn't running |
| A tenant's margins (`TenantRateSheet`) | `t:{tenant}:tenant-rates:{tenant day}:{margin version}` | `SaveValuationSettingsCommand` calls `TenantRatesVersion.Advance` after `SaveChangesAsync` | 1 h nominal, 10 min actual (L1 cap) — backstop for a version nobody bumps |
| A tenant's price-screen board (`PriceScreenQuotes`) | `t:{tenant}:price-screen-quotes:{currency}:{rate stamp}:{margin version}` | Either of the above | 10 s — cleanup only; the key moves with every rate copy (5 s) |

**Why not `RemoveByTagAsync`.** HybridCache's delete is logical — an entry is marked expired as of the
call, with no documented guarantee for a factory already mid-flight when the call lands. A save that
invalidates by tag can race a read that started just before it: the read's factory can finish *after*
the delete and write the pre-save value back in under the same key — for a margin table, that is the
drawer selling against an hour-old spread. A version sidesteps the race rather than closing it: the save
bumps the counter only after its own write commits, so a read that began before the bump can only ever
write the old key, and a read after the bump asks for a key no stale value was ever written under.

**Only where a stale read is a wrong price.** A report or a dropdown that is merely slow to refresh has
no such requirement and keeps `ICacheInvalidating` + `RemoveByTagAsync`; nothing is gained by versioning
it, and a version needs a place to live (see the trap below).

**A restarted process never meets the last one's keys.** `RateFeed.Version` re-derives itself from
the newest `Id` on every poll, so a restart is invisible to it — the next poll just catches back up.
`TenantRatesVersion` and the rate copy's own load-stamp (`RateSnapshot.Stamp` — what `PriceScreenQuotes`'
key calls the rate stamp) have nothing in the database to re-derive them from, so each process counts them
from a random origin of its own (`Random.Shared.NextInt64()`) rather than from zero. Counted from zero, a
restart would rebuild the very keys the previous process wrote; harmless with only L1, but an L2 (Redis —
`CachingServiceExtensions`, enabling it needs no application-layer change) outlives the process and would
hand back a pre-save margin as current for up to that cache's own lifetime. The origin keeps a restart
safe; it does not make a version shared — a save on one server still moves only that server's count (see
[SSE-SCALING.md](SSE-SCALING.md) § The single-server trap).

## Adding one

**Query** — implement `ICacheableQuery` (+ `ITenantScoped`), pick or add a tag, return it from `Tags`,
audit every command that mutates the aggregate. **If the result varies by parameter, override `CacheKey`**
— the default is the class name, and sharing one key across parameter combinations is silent data
corruption:

```csharp
string ICacheableQuery.CacheKey => $"{nameof(GetFooQuery)}:{Param1}:{Param2}";
```

**Command** — implement `ICacheInvalidating` and list the tags from the table above; use the manual
pattern for SuperAdmin cross-tenant commands.

## The factory runs on the caller's flow

**`HybridCacheService` hands HybridCache `CancellationToken.None`, and calls the factory with it —
never pass a request's token through.** Given a cancellable token, HybridCache runs the factory on a
thread-pool work item that does not flow the `ExecutionContext`: the factory sees no `HttpContext`, so
`ICurrentUser` reads no one, anything the factory decides by it answers for no tenant, and the result is
cached under this tenant's key. With `None` the factory runs inline on the caller's own flow.

## L1 staleness

`RemoveByTagAsync` clears L2 immediately. **L1 on other instances stays stale up to 10 min.** Invisible
single-instance; real in multi-instance.
