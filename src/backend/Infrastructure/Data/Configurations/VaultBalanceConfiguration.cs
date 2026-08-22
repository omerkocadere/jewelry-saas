using KuyumSmart.Domain.Vaults;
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
        //
        // HasFilter(null) is load-bearing. EF's SQL Server provider adds "WHERE <col> IS NOT NULL" to a
        // unique index over nullable columns by default — and every row here leaves at least two of the
        // three discriminators null (cash sets only Currency, scrap only Purity, a coin only
        // GoldCoinId), so that filter matches nothing and the index constrains nothing. Suppressing it
        // gives SQL Server's own rule, which treats NULLs as equal: two "CASH:TRY" rows collide, which
        // is the point.
        builder
            .HasIndex(b => new
            {
                b.VaultId,
                b.Kind,
                b.Currency,
                b.Purity,
                b.GoldCoinId,
            })
            .IsUnique()
            .HasFilter(null);

        // One column for money, grams and pieces. (18,2) is the superset: lira to the kuruş, grams to
        // the centigram — which is all a jeweler's scale reads — and a whole number of coins.
        builder.Property(b => b.Quantity).HasPrecision(18, 2);

        // Two sellers taking from the same drawer at once would otherwise both read "5 çeyrek", both
        // write "4", and lose a sale. The handler catches DbUpdateConcurrencyException and returns 409.
        builder.Property(b => b.RowVersion).IsRowVersion();

        builder
            .HasOne<Vault>()
            .WithMany(v => v.Balances)
            .HasForeignKey(b => b.VaultId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
