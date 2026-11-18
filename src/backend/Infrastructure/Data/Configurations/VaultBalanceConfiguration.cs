using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Data.ModelConfiguration;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class VaultBalanceConfiguration : IEntityTypeConfiguration<VaultBalance>
{
    public void Configure(EntityTypeBuilder<VaultBalance> builder)
    {
        // Computed from the four columns below. Persisting a copy would be a second thing to keep in
        // step with the constraint that actually holds the row unique.
        builder.Ignore(b => b.Asset);

        // One row per valuable per drawer.
        builder.HasUniqueValuablePerParent(nameof(VaultBalance.VaultId));

        // One column for money, grams and pieces. (18,2) is the superset: lira to the kuruş, grams to
        // the centigram — which is all a jeweler's scale reads — and a whole number of coins.

        // Two sellers taking from the same drawer at once would otherwise both read "5 çeyrek", both
        // write "4", and lose a sale. The handler catches DbUpdateConcurrencyException and returns 409.
        builder.Property(b => b.RowVersion).IsRowVersion();

        builder
            .HasOne<Vault>()
            .WithMany(v => v.Balances)
            .HasForeignKey(b => new { b.TenantId, b.VaultId })
            .HasPrincipalKey(v => new { v.TenantId, v.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
