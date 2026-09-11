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

        // Six decimals, matching VaultCostBasis.PureGoldCost — and it has to, because that anchor is
        // written straight into this column by ResetVaultCostBasis. At three it truncated on the way
        // in: the command rounds its figure to six and the column kept three, so a declared basis and
        // the position it seeded disagreed from the moment it was declared, and VaultPositionDtos went
        // on calling what it read here "the replay's own unrounded figure".
        //
        // Not a display width. Every screen still renders three; what stops being lost is the round
        // trip, and it matters more as the pot grows — a lira is carried at 0,00014 has, so a shop's
        // cash position is a sum of figures that only exist below the third decimal.
        builder.Property(p => p.PureGoldCost).HasPrecision(18, 6);

        // A fiş completing between the cost reset's read and its write would otherwise be overwritten
        // by it: the movement stays in the ledger, so the row stops agreeing with the movements that
        // built it, and every later payout books the wrong kâr. The handlers catch
        // DbUpdateConcurrencyException and return 409 — see VaultAssetPosition.RowVersion.
        builder.Property(p => p.RowVersion).IsRowVersion();
    }
}
