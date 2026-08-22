using KuyumSmart.Domain.CurrentAccounts;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class CurrentAccountBalanceConfiguration : IEntityTypeConfiguration<CurrentAccountBalance>
{
    public void Configure(EntityTypeBuilder<CurrentAccountBalance> builder)
    {
        // One row per unit per account. Balances are never netted across units — a gold debt is not
        // a lira debt.
        builder.HasIndex(b => new { b.CurrentAccountId, b.Unit }).IsUnique();

        // precision(18,2) serves both registers: lira to the kuruş, grams to the centigram — which is
        // what a jeweler's scale reads anyway.
        builder.Property(b => b.Balance).HasPrecision(18, 2);

        // Two sellers posting to the same customer at once would otherwise silently lose one of the
        // two movements. The handler catches DbUpdateConcurrencyException and returns 409.
        builder.Property(b => b.RowVersion).IsRowVersion();
    }
}
