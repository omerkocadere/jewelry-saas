# EF Core — Global Query Filter "Required End" Warning

## Problem

EF Core (event id `PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning`) emits a startup warning when:

1. A **principal entity** (e.g. `Product`, `InventoryStock`, `Subscription`) has a **global query filter** (soft-delete or tenant isolation), and
2. A **dependent entity** (e.g. `ProductImage`, `InventoryStockDetail`, `SubscriptionPeriod`) references the principal through a **required relationship** (non-nullable FK), and
3. The dependent itself has **no matching filter**.

Example warning text:

```
Entity 'InventoryStock' has a global query filter defined and is the required end of a
relationship with entity 'InventoryStockDetail'. This may lead to unexpected results
when the required entity is filtered out.
```

### Why EF complains

`Include(...)` against a required navigation generates an `INNER JOIN`, so the parent query's row count silently drops once the principal filter eliminates rows. This is fine for read paths that always start from the principal — every parent that survives the filter brings its dependents along — but it confuses developers who later try to query the dependent directly.

## The chosen fix — `IsRequired(false)` on the model side

[Microsoft's primary recommendation](https://learn.microsoft.com/ef/core/querying/filters#query-filters-and-required-navigations) is to mark the dependent → principal navigation as optional **at the EF model level**. The FK column stays `NOT NULL` in the database (Nullable Reference Types keeps the C# property non-nullable), but EF stops treating the relationship as required when reasoning about query shape.

```csharp
// ProductImageConfiguration.cs
builder.HasOne(pi => pi.Product).WithMany(p => p.Images).IsRequired(false);
```

This is the simplest fix, suppresses the warning cleanly, and produces no migration.

### Why we picked this over the matching-filter pattern

EF docs describe a second option ("specify consistent filters on both ends") that mirrors the principal's filter onto the dependent, so direct dependent queries (`db.ProductImages.ToListAsync()`) stay tenant-scoped automatically. KuyumSmart used to do this. We removed it because:

1. **The few direct dependent queries we do have are already guarded by a principal tenant check.** A repo-wide grep finds only one read path that touches these dependents directly — `GetInventoryScanProductsQuery` queries `InventoryStockDetails` and `InventoryStockProductSnapshots` filtered by `InventoryStockId`, but only after first verifying the parent `InventoryStock` exists under the current tenant via the tenant-filtered `dbContext.InventoryStocks.AnyAsync(...)`. All other access is `Add(...)` / `RemoveRange(...)` (which bypass query filters anyway) or `Include(...)` from the principal. Future direct dependent queries **must** apply the same parent-existence guard or denormalize `TenantId` onto the dependent.
2. **The dummy-context pattern adds boilerplate.** Each dependent config needed a `private readonly ApplicationDbContext _context = null!;` field plus an `internal CurrentTenantId` accessor on the DbContext just so the filter lambda could reference it. That's three concepts (model field, EF rewriter magic, DbContext visibility leak) introduced to solve a problem we can solve at the call site.
3. **Extra `INNER JOIN` cost.** Matching filters force an additional join to the principal whenever the dependent is queried at all.

| Concern                                  | `IsRequired(false)` (current)                    | Matching named filters (rejected)                         |
| ---------------------------------------- | ------------------------------------------------ | --------------------------------------------------------- |
| Warning suppressed                       | ✅                                               | ✅                                                        |
| Boilerplate per dependent                | 1 line                                           | dummy field + 1–2 `HasQueryFilter` calls + DbContext leak |
| Direct dependent queries tenant-isolated | ❌ (irrelevant — we never write such queries)    | ✅                                                        |
| `Include(...)` SQL shape                 | LEFT JOIN (functionally identical for our reads) | INNER JOIN + extra principal join on direct queries       |
| Migration impact                         | none                                             | none                                                      |
| Microsoft recommendation                 | Primary                                          | Alternative                                               |

If a future requirement introduces direct queries against one of these dependents (e.g. an admin tool listing every `ProductImage` across a tenant), revisit this decision for that specific entity and add matching filters there.

## Entities currently using `IsRequired(false)`

| Dependent                       | Principal        | Principal filters that triggered the warning |
| ------------------------------- | ---------------- | -------------------------------------------- |
| `ProductImage`                  | `Product`        | `SoftDelete` + `TenantFilter`                |
| `InventoryStockDetail`          | `InventoryStock` | `TenantFilter`                               |
| `InventoryStockDetail`          | `Product`        | `SoftDelete` + `TenantFilter`                |
| `InventoryStockParticipant`     | `InventoryStock` | `TenantFilter`                               |
| `InventoryStockProductSnapshot` | `InventoryStock` | `TenantFilter`                               |
| `SubscriptionPeriod`            | `Subscription`   | `TenantFilter`                               |
| `TransferRequestItem`           | `Product`        | `SoftDelete` + `TenantFilter`                |
| `TransferRequestItem`           | `TransferRequest`| `SoftDelete` + `TenantFilter`                |

## Checklist — adding a new dependent entity

When you create a new entity that:

- Is a **dependent** (has a non-nullable FK to another entity), AND
- The **principal** implements `ITenantEntity`, `ISoftDeletable`, or any interface that triggers a global query filter, AND
- The dependent itself does NOT implement those interfaces

→ Add a single line to its `IEntityTypeConfiguration<T>`:

```csharp
builder.HasOne(d => d.Principal).WithMany(p => p.Dependents).IsRequired(false);
```

…unless you intend to query the dependent directly via `dbContext.Dependents.Where(...)`. In that case, switch to the matching-filter pattern for that entity (see [MS docs](https://learn.microsoft.com/ef/core/querying/filters#query-filters-and-ientitytypeconfiguration)) and document the reason in the config file.

If the dependent **does** implement `ITenantEntity` / `ISoftDeletable` itself (its own denormalized columns), no manual configuration is needed — the auto-discovery in `BuildQueryFilters` handles it.

## Related edge case — `IgnoreQueryFilters` is query-level, not per-subquery

The named-filter API reads as if it scoped to the queryable it is called on. It does not: EF applies
`IgnoreQueryFilters([...])` to **every** entity type in the query it terminates.

This bit the "name a deleted user" work. `ApplicationUser` is soft-deleted, so a departed colleague
disappeared from every audit column that resolved their name through a `Users` JOIN. The obvious fix —
lifting `SoftDelete` on the list query — would also lift it off the soft-deletable `Product` or
`TransferRequest` being paged, leaking trashed rows to fix a missing name.

The pattern that works is two steps: page the rows, then resolve the names in a **separate query over
`Users` alone**, where the bypass can do no collateral damage.

```csharp
var page = await query.ProjectToPagedAsync<TransferRequestSummaryDto>(request);

// Users only — Users.WithDeleted() inside, TenantFilter still on.
var names = await dbContext.Users.ResolveAsync(
    page.Items.SelectMany(r => new[] { r.RequestedByUserId, r.ReviewedByUserId }),
    cancellationToken
);
```

`Application/Common/UserNames/UserNameExtensions.cs` owns that bypass and is the only place in the
codebase that lifts `SoftDelete` off users. Full rationale in
[PROJECT-PLAN-REFERENCE.md → Naming a deleted user](PROJECT-PLAN-REFERENCE.md#naming-a-deleted-user).

> **Consequence for projections.** A user's name can no longer be read off a navigation
> (`src.CreatedByUser!.FirstName`) or an inline JOIN in a Mapster config — the filter rides along and
> blanks it. Project the **ID** and resolve afterwards. `ParticipantMappingConfig` was deleted for
> exactly this reason; `ParticipantEnrichment.WithNames` replaced it.

## Notes & gotchas

- **NRT keeps the schema correct.** The navigation property `public Product? Product { get; set; }` is nullable to satisfy the relationship pattern, but the FK property `public int ProductId { get; set; }` stays non-nullable, so EF generates a `NOT NULL` column. Model and database stay aligned at the column level even though they technically disagree about whether the relationship is required.
- **Filter bypass still works.** `IgnoreQueryFilters([QueryFilters.Tenant])` continues to disable the principal's tenant filter exactly as before — the change here only affects the dependent's relationship metadata.
