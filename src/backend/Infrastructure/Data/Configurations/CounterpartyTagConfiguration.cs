using KuyumSmart.Domain.Counterparties;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class CounterpartyTagConfiguration : IEntityTypeConfiguration<CounterpartyTag>
{
    public void Configure(EntityTypeBuilder<CounterpartyTag> builder)
    {
        builder.Property(t => t.Name).HasMaxLength(50);
        builder.Property(t => t.Color).HasMaxLength(30);

        builder.HasIndex(t => new { t.TenantId, t.Name }).IsUnique().HasFilter("[IsDeleted] = 0");

        // No statement was found to read this, but its PROD history is short: plans before 2026-10-08 name it
        // IX_CustomerTags_IsDeleted. The index audit 30 days after release decides it (#239).
        builder.HasIndex(t => t.IsDeleted);

        // Its links (CounterpartyTagLinkConfiguration) carry this tenant and are held to it by the pair.
        builder.HasAlternateKey(t => new { t.TenantId, t.Id });
    }
}
