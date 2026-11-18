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

        // One live account per customer: a card whose account was deleted may open another. It is also the index of
        // the 1:1 key to the card, the pair (TenantId, CounterpartyId), configured on the Customer side; without it EF
        // would make the key its own unique index over every row, deleted ones included.
        builder.HasIndex(a => new { a.TenantId, a.CounterpartyId }).IsUnique().HasFilter("[IsDeleted] = 0");

        // A tenant's count can intersect this with the TenantId index under the tenant filter's equality, as the AI
        // Studio library's does. PROD has no history of that plan yet: the index audit 30 days after release decides
        // it (#239).
        builder.HasIndex(a => a.IsDeleted);

        // precision(18,2) covers a lira limit; a gram limit fits comfortably inside it. One column
        // rather than two because CreditLimitUnit already says which it is.

        // Its balances and entries carry this tenant and are held to it by the pair.
        builder.HasAlternateKey(a => new { a.TenantId, a.Id });

        builder
            .HasMany(a => a.Balances)
            .WithOne()
            .HasForeignKey(b => new { b.TenantId, b.CurrentAccountId })
            .HasPrincipalKey(a => new { a.TenantId, a.Id })
            .OnDelete(DeleteBehavior.Cascade);

        // Restrict, not Cascade: the ledger is the audit trail. Deleting an account must not be able
        // to erase the movements that explain its balance.
        builder
            .HasMany(a => a.Entries)
            .WithOne()
            .HasForeignKey(e => new { e.TenantId, e.CurrentAccountId })
            .HasPrincipalKey(a => new { a.TenantId, a.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
