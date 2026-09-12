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
        // Six decimals, not the three every fine-gram figure is *shown* at. An anchor is the one
        // place a money declaration crosses into has, and 92.000 TL at 7.000 a gram is 13,142857...
        // — a figure with no three-decimal form. Stored at three, the entry rate read back off it
        // came to 6.999,92 against the 7.000 that was typed. The screens still render `fineGram`, so
        // nothing on them gains a digit; only the round trip stops losing one.
        builder.Property(b => b.PureGoldCost).HasPrecision(18, 6);
        builder.Property(b => b.RealizedPureGold).HasPrecision(18, 6);

        // "Has this valuable been settled through movement N" — VaultPositionSeeder.Unsettled, a
        // correlated EXISTS over the whole movement table, which is the only query here that seeks
        // rather than reads the table whole.
        //
        // The trailing column used to be EffectiveAt, justified as "the newest anchor for this
        // valuable". Nothing asks that in SQL: VaultLedgerReads.LatestAnchorsAsync materialises the
        // tenant's handful of rows and picks the newest in memory, deliberately — so the column
        // served no query and was paid for on every write. SettledThroughMovementId is the one the
        // EXISTS ranges on, and it turns that predicate into a seek.
        //
        // Deliberately NOT unique: the rows are a history, and superseding one is how a period is
        // closed. Uniqueness here would force an update in place and destroy the audit trail that
        // explains where a period's profit went.
        builder.HasIndex(
            nameof(VaultCostBasis.TenantId),
            nameof(VaultCostBasis.Kind),
            nameof(VaultCostBasis.Currency),
            nameof(VaultCostBasis.Purity),
            nameof(VaultCostBasis.GoldCoinId),
            nameof(VaultCostBasis.SettledThroughMovementId)
        );
    }
}
