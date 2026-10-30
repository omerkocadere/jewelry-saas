using KuyumSmart.Domain.CurrentAccounts;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class CurrentAccountConfiguration : IEntityTypeConfiguration<CurrentAccount>
{
    public void Configure(EntityTypeBuilder<CurrentAccount> builder)
    {
        // IsActive carries no store default: HasDefaultValue(true) on a bool makes false the sentinel,
        // and EF would then drop it from the INSERT — an account could never be created closed. The
        // Open factory sets it, the same way TenantSettings.AllowPublicProducts is handled.

        // One account per customer. The 1:1 relationship itself is configured on the Customer side.
        builder.HasIndex(a => a.CounterpartyId).IsUnique().HasFilter("[IsDeleted] = 0");

        // A tenant's count can intersect this with the TenantId index under the tenant filter's equality, as the AI
        // Studio library's does. PROD has no history of that plan yet: the index audit 30 days after release decides
        // it (#239).
        builder.HasIndex(a => a.IsDeleted);

        // precision(18,2) covers a lira limit; a gram limit fits comfortably inside it. One column
        // rather than two because CreditLimitUnit already says which it is.

        builder
            .HasMany(a => a.Balances)
            .WithOne()
            .HasForeignKey(b => b.CurrentAccountId)
            .OnDelete(DeleteBehavior.Cascade);

        // Restrict, not Cascade: the ledger is the audit trail. Deleting an account must not be able
        // to erase the movements that explain its balance.
        builder
            .HasMany(a => a.Entries)
            .WithOne()
            .HasForeignKey(e => e.CurrentAccountId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
