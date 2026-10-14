using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class IdentityVerificationConfiguration : IEntityTypeConfiguration<IdentityVerification>
{
    public void Configure(EntityTypeBuilder<IdentityVerification> builder)
    {
        builder.Property(v => v.Snapshot).IsRequired();
        builder.Property(v => v.Evidence).IsRequired();
        builder.Property(v => v.EvidenceContentType).HasMaxLength(50).IsUnicode(false).IsRequired();
        builder.Property(v => v.DocumentFrontContentType).HasMaxLength(50).IsUnicode(false);
        builder.Property(v => v.DocumentBackContentType).HasMaxLength(50).IsUnicode(false);
        builder.Property(v => v.DisclosureVersion).HasMaxLength(20).IsUnicode(false).IsRequired();
        builder.Property(v => v.VerifiedByFullName).HasMaxLength(200).IsRequired();

        // Restrict: a card with identifications is never deleted (DeleteCounterpartyCommand refuses it), and nothing may take
        // eight years of evidence along with a card.
        builder
            .HasOne<Counterparty>()
            .WithMany()
            .HasForeignKey(v => v.CounterpartyId)
            .OnDelete(DeleteBehavior.Restrict);

        // "This card's last identification" — the identity screen asks it; so does the audit.
        builder.HasIndex(v => new
        {
            v.TenantId,
            v.CounterpartyId,
            v.VerifiedAt,
        });
    }
}
