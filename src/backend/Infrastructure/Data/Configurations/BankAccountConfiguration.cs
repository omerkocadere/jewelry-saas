using KuyumSmart.Domain.Banking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class BankAccountConfiguration : IEntityTypeConfiguration<BankAccount>
{
    public void Configure(EntityTypeBuilder<BankAccount> builder)
    {
        builder.Property(a => a.Name).HasMaxLength(100).IsRequired();

        // 34 for a Turkish IBAN, and the longest anywhere is 34 too.
        builder.Property(a => a.Iban).HasMaxLength(34);

        // Filtered on IsDeleted so the name frees up when the account is removed — the same rule the
        // vault name follows.
        builder.HasIndex(a => new { a.TenantId, a.Name }).IsUnique().HasFilter("[IsDeleted] = 0");
    }
}
