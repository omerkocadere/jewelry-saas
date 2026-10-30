# EF Core — Global Query Filter "Required End" Warning

## The warning

`PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning` fires at startup when a
**principal** carries a global query filter (soft-delete or tenant), a **dependent** references it
through a required navigation, and the dependent has **no filter at all** (EF 10,
`ModelValidator.ValidateQueryFilters`):

```
Entity 'InventoryStock' has a global query filter defined and is the required end of a
relationship with entity 'InventoryStockDetail'. This may lead to unexpected results
when the required entity is filtered out.
```

Every tenant-owned table carries its own `TenantId` and the tenant filter since `TenantOwnedChildTables`
(2026-10-30, spec §8.5 of the tenant-isolation design), so no tenant entity can trigger it. A dependent with no
filter of its own under a filtered principal still would.

## What is left: the rows of a binned principal

`Include(...)` across a required navigation is an `INNER JOIN`, and the principal's **soft-delete** filter, which
a dependent row does not carry, then drops the dependents of a binned principal along with it. Where those rows must
survive — a scan's read of a piece binned since, the items of a binned transfer — the relationship is optional **at the
EF model level** ([Microsoft's recommendation](https://learn.microsoft.com/ef/core/querying/filters#query-filters-and-required-navigations)):
the `Include` stays a `LEFT JOIN`. The FK column stays `NOT NULL`; no migration.

```csharp
// ProductImageConfiguration.cs
builder.HasOne(pi => pi.Product).WithMany(p => p.Images)
    .HasForeignKey(pi => new { pi.TenantId, pi.ProductId }).HasPrincipalKey(p => new { p.TenantId, p.Id })
    .IsRequired(false);
```

Mirroring the principal's soft-delete filter onto the dependent instead would hide exactly the rows the `LEFT JOIN`
keeps, from every direct read, and costs a join to the principal on each. A read of a dependent that must not see a
binned principal's rows asks the principal.

## Entities currently using `IsRequired(false)`

A relationship whose principal has only the tenant filter is required: `InventoryStockDetail`,
`InventoryStockParticipant`, `InventoryStockProductSnapshot` → `InventoryStock`; `SubscriptionPeriod` →
`Subscription`. These keep the rows of a binned (soft-deleted) principal:

| Dependent                     | Principal (soft-deletable) |
| ----------------------------- | -------------------------- |
| `ProductImage`                | `Product`                  |
| `InventoryStockDetail`        | `Product`                  |
| `TransferRequestItem`         | `Product`                  |
| `TransferRequestItem`         | `TransferRequest`          |
| `CounterpartyTagLink`         | `Counterparty`             |
| `CounterpartyTagLink`         | `CounterpartyTag`          |
| `VaultUser`                   | `Vault`                    |
| `InventoryStockParticipant`   | `ApplicationUser`          |
| `VaultUser`                   | `ApplicationUser`          |
| `AiStudioInspirationFavorite` | `AiStudioInspiration`      |

**Adding a dependent:** under a soft-deletable principal whose binned rows it must outlive, make it
`IsRequired(false)` and add it here. Anything else is a required relationship, and a tenant-owned dependent is an
`ITenantEntity` with its own filter.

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
