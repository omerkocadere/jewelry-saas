# EF Core — Global Query Filter "Required End" Warning

## The warning

`PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning` fires at startup when a
**principal** carries a global query filter (soft-delete or tenant), a **dependent** references it
through a non-nullable FK, and the dependent has no matching filter:

```
Entity 'InventoryStock' has a global query filter defined and is the required end of a
relationship with entity 'InventoryStockDetail'. This may lead to unexpected results
when the required entity is filtered out.
```

`Include(...)` across a required navigation is an `INNER JOIN`, so parent rows silently disappear once
the principal filter eliminates them.

## The fix — `IsRequired(false)` on the model side

[Microsoft's primary recommendation](https://learn.microsoft.com/ef/core/querying/filters#query-filters-and-required-navigations):
mark the dependent → principal navigation optional **at the EF model level**. The FK column stays
`NOT NULL` (NRT keeps the C# FK property non-nullable); EF just stops treating the relationship as
required when reasoning about query shape. One line, no migration.

```csharp
// ProductImageConfiguration.cs
builder.HasOne(pi => pi.Product).WithMany(p => p.Images).IsRequired(false);
```

**Why not the matching-filter pattern** (mirroring the principal's filter onto the dependent, which EF
docs list as the alternative — KuyumSmart used to do it):

- Every direct dependent query we have is already guarded by a principal tenant check. Only
  `GetInventoryScanProductsQuery` queries dependents directly, and it first verifies the parent
  `InventoryStock` through the tenant-filtered `dbContext.InventoryStocks.AnyAsync(...)`. Everything
  else is `Add`/`RemoveRange` (which bypass filters anyway) or `Include` from the principal.
- It costs a dummy `ApplicationDbContext` field per config plus an `internal CurrentTenantId` accessor
  on the DbContext — three concepts to solve something the call site already solves.
- It forces an extra `INNER JOIN` to the principal on every dependent query.

> **Every dependent carries its own `TenantId`** (`TenantOwnedChildTables`, spec §8.5 of the tenant-isolation
> design), so the tenant filter covers a direct read of it and the parent-existence guards are defence in depth.
> What a direct read does not get is the principal's **soft-delete** filter: a query of a dependent that must not
> see a binned parent's rows asks the parent, or that entity switches to matching filters and says why in its
> config file.

## Entities currently using `IsRequired(false)`

Every tenant-owned table carries its own `TenantId` since `TenantOwnedChildTables` (2026-10-30), so a dependent
is never short of the principal's tenant filter: what is left is the soft-delete filter, which a dependent row
does not carry. A dependent whose principal has only the tenant filter is a required relationship again
(`InventoryStockDetail`, `InventoryStockParticipant`, `InventoryStockProductSnapshot` → `InventoryStock`;
`SubscriptionPeriod` → `Subscription`).

| Dependent                       | Principal             | Principal filter the dependent lacks |
| ------------------------------- | --------------------- | ------------------------------------ |
| `ProductImage`                  | `Product`             | `SoftDelete`                         |
| `InventoryStockDetail`          | `Product`             | `SoftDelete`                         |
| `TransferRequestItem`           | `Product`             | `SoftDelete`                         |
| `TransferRequestItem`           | `TransferRequest`     | `SoftDelete`                         |
| `CounterpartyTagLink`           | `Counterparty`        | `SoftDelete`                         |
| `CounterpartyTagLink`           | `CounterpartyTag`     | `SoftDelete`                         |
| `VaultUser`                     | `Vault`               | `SoftDelete`                         |
| `InventoryStockParticipant`     | `ApplicationUser`     | `SoftDelete`                         |
| `VaultUser`                     | `ApplicationUser`     | `SoftDelete`                         |
| `AiStudioInspirationFavorite`   | `AiStudioInspiration` | `SoftDelete` (principal is platform-owned, so no `TenantFilter`) |

**Adding a new dependent:** if its principal triggers a filter and the dependent implements none of
those interfaces itself, add the `IsRequired(false)` line to its `IEntityTypeConfiguration<T>`. If the
dependent *does* implement `ITenantEntity` / `ISoftDeletable` (its own denormalized columns), nothing is
needed — `BuildQueryFilters` auto-discovery handles it.

## `IgnoreQueryFilters` is query-level, not per-subquery

The named-filter API reads as if it scoped to the queryable it is called on. It does not: EF applies
`IgnoreQueryFilters([...])` to **every** entity type in the query it terminates. Lifting `SoftDelete`
to resolve a deleted user's name inside a list query would also lift it off the `Product` or
`TransferRequest` being paged, leaking trashed rows.

The pattern that works is two steps — page the rows, then resolve against `Users` alone, where the
bypass can do no collateral damage:

```csharp
var page = await query.ProjectToPagedAsync<TransferRequestSummaryDto>(request);
var names = await dbContext.Users.ResolveAsync(
    page.Items.SelectMany(r => new[] { r.RequestedByUserId, r.ReviewedByUserId }), cancellationToken);
```

`Application/Common/UserNames/UserNameExtensions.cs` owns that bypass and is the only place in the
codebase that lifts `SoftDelete` off users — rules in
[PROJECT-PLAN-REFERENCE.md → Naming a deleted user](../PROJECT-PLAN-REFERENCE.md#naming-a-deleted-user).

> **Consequence for projections.** A user's name can no longer be read off a navigation
> (`src.CreatedByUser!.FirstName`) or an inline JOIN in a Mapster config — the filter rides along and
> blanks it. Project the **ID** and resolve afterwards. `ParticipantMappingConfig` was deleted for
> exactly this reason; `ParticipantEnrichment.WithNames` replaced it.

`IgnoreQueryFilters([QueryFilters.Tenant])` still disables the principal's tenant filter exactly as
before — `IsRequired(false)` only changes the dependent's relationship metadata.
