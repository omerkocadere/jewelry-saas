using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Data.ModelConfiguration;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class VaultAssetPositionConfiguration : IEntityTypeConfiguration<VaultAssetPosition>
{
    public void Configure(EntityTypeBuilder<VaultAssetPosition> builder)
    {
        // Computed from the four columns below, like every other table that holds a valuable.
        builder.Ignore(p => p.Asset);

        // Read by the arithmetic, never stored: it is the three fields below in one shape.
        builder.Ignore(p => p.Snapshot);

        // One row per valuable per tenant. Cost belongs to the shop, so the tenant is the parent here
        // where a drawer is the parent of a balance — see VaultAssetPosition.
        builder.HasUniqueValuablePerParent(nameof(VaultAssetPosition.TenantId));

        // (18,2) matches VaultBalance.Quantity exactly, so this row can never be finer than the
        // balances it is reconciled against.
        builder.Property(p => p.Quantity).HasPrecision(18, 2);

        // A computed fine-gold figure, not something anyone weighed — the module's three decimals.
        builder.Property(p => p.PureGoldCost).HasPrecision(12, 3);
    }
}
