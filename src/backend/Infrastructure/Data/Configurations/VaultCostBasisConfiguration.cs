using KuyumSmart.Domain.Vaults;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class VaultCostBasisConfiguration : IEntityTypeConfiguration<VaultCostBasis>
{
    public void Configure(EntityTypeBuilder<VaultCostBasis> builder)
    {
        // Computed from the four columns below, exactly as on VaultBalance and VaultMovement.
        builder.Ignore(b => b.Asset);

        // Derived from the pair above it. Persisting it would be a second answer free to drift.
        builder.Ignore(b => b.UnitCostPureGold);

        builder.Property(b => b.Reason).HasMaxLength(200).IsRequired();

        // Quantity takes the house (18,2) default — the same width as VaultBalance.Quantity, so an
        // anchor can never claim a precision the balance it is reconciled against cannot hold.
        builder.Property(b => b.PureGoldCost).HasPrecision(12, 3);
        builder.Property(b => b.RealizedPureGold).HasPrecision(12, 3);

        // "The newest anchor for this valuable" — the only question this table is asked, and asked on
        // every position read. Deliberately NOT unique: the rows are a history, and superseding one is
        // how a period is closed. Uniqueness here would force an update in place and destroy the audit
        // trail that explains where a period's profit went.
        builder.HasIndex(
            nameof(VaultCostBasis.TenantId),
            nameof(VaultCostBasis.Kind),
            nameof(VaultCostBasis.Currency),
            nameof(VaultCostBasis.Purity),
            nameof(VaultCostBasis.GoldCoinId),
            nameof(VaultCostBasis.EffectiveAt)
        );
    }
}
