# EF Core — Global Query Filter "Required End" Warning

## Problem

EF Core emits a startup warning when:

1. A **principal entity** (e.g., `Product`, `InventoryStock`, `Subscription`) has a **global query filter** (soft-delete or tenant isolation), and
2. A **dependent entity** (e.g., `ProductImage`, `InventoryStockDetail`, `SubscriptionPeriod`) references the principal through a **required relationship** (non-nullable FK).

Example warning text:

```
Entity 'InventoryStock' has a global query filter defined and is the required end of a
relationship with entity 'InventoryStockDetail'. This may lead to unexpected results
when the required entity is filtered out.
```

### Why it happens

When the principal is filtered out by the global filter, the dependent's navigation property would return `null` even though the relationship is modelled as required. EF Core warns that a consumer querying dependents via navigation may get an inconsistent graph.

---

## Solution Pattern

**Configure the relationship as `IsRequired(false)`** in the dependent entity's `IEntityTypeConfiguration<T>`:

```csharp
// ProductImageConfiguration.cs (the canonical example in this codebase)
builder
    .HasOne(pi => pi.Product)
    .WithMany(p => p.Images)
    .IsRequired(false)             // ← suppresses the warning
    .OnDelete(DeleteBehavior.Cascade);
```

### Why `IsRequired(false)` is safe here

| Concern                    | Explanation                                                                                                                                                                                                                                                                                         |
| -------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Schema change**          | `<Nullable>enable</Nullable>` (NRT) is set globally in `Directory.Build.props`. With NRT, EF Core derives column nullability from the C# property type (`int` → `NOT NULL`). `IsRequired(false)` on the relationship updates only the **EF model flag**, not the schema. No migration is generated. |
| **Runtime data integrity** | The FK column remains `NOT NULL` in SQL Server. The dependent always has a valid FK value; the navigation returns `null` only when the principal is intentionally filtered out by the tenant or soft-delete filter.                                                                                 |
| **Cascade behaviour**      | `OnDelete(DeleteBehavior.Cascade)` is preserved. Deleting the principal still deletes all dependents.                                                                                                                                                                                               |

---

## Entities Fixed in This Codebase

| Configuration file                           | Relationship                                     | Filter on principal          |
| -------------------------------------------- | ------------------------------------------------ | ---------------------------- |
| `ProductImageConfiguration`                  | `ProductImage → Product`                         | SoftDelete (ISoftDeletable)  |
| `InventoryStockDetailConfiguration`          | `InventoryStockDetail → InventoryStock`          | TenantFilter (ITenantEntity) |
| `InventoryStockProductSnapshotConfiguration` | `InventoryStockProductSnapshot → InventoryStock` | TenantFilter (ITenantEntity) |
| `SubscriptionPeriodConfiguration`            | `SubscriptionPeriod → Subscription`              | TenantFilter (ITenantEntity) |

---

## Special Case: Composite Primary Key

`InventoryStockProductSnapshot` uses a composite PK `{ InventoryStockId, ProductId }` where `InventoryStockId` is simultaneously the FK and part of the PK. Even in this case, the same pattern applies:

```csharp
builder
    .HasOne(x => x.InventoryStock)
    .WithMany(s => s.ProductSnapshots)
    .HasForeignKey(x => x.InventoryStockId)
    .IsRequired(false)             // ← model-level only; PK column stays NOT NULL
    .OnDelete(DeleteBehavior.Cascade);
```

Because NRT is enabled, EF Core does **not** attempt to make the PK column nullable. The `IsRequired(false)` flag is recorded in the model metadata and suppresses the startup warning without any schema side effect.

---

## Checklist — Adding a New Entity

When you create a new entity that:

- Is a **dependent** (has an FK pointing to another entity), AND
- The **principal** implements `ITenantEntity`, `ISoftDeletable`, or any interface that causes a global query filter to be applied

→ Add `.IsRequired(false)` to the relationship in the dependent's `IEntityTypeConfiguration<T>`. Include the comment explaining why (see examples above).

> **No migration needed** as long as the FK property in C# is a non-nullable value type (`int`, `Guid`, etc.) and NRT is enabled.
