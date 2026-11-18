using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class FreezeListMatchConfiguration : IEntityTypeConfiguration<FreezeListMatch>
{
    public void Configure(EntityTypeBuilder<FreezeListMatch> builder)
    {
        // A decision, a supersede and a reopen each move the status from the one they read: two owners deciding at once, or
        // an owner and a screening, cannot both write over it.
        builder.Property(m => m.Status).IsConcurrencyToken();
        builder.Property(m => m.CardFingerprint).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(m => m.EntryFingerprint).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(m => m.EntryFullName).HasMaxLength(1000).IsRequired();
        builder.Property(m => m.EntryNationality).HasMaxLength(500);
        builder.Property(m => m.EntryBirthDate).HasMaxLength(500);
        builder.Property(m => m.EntryBirthPlace).HasMaxLength(1000);
        builder.Property(m => m.EntryMotherName).HasMaxLength(500);
        builder.Property(m => m.EntryFatherName).HasMaxLength(500);
        builder.Property(m => m.EntryOrganization).HasMaxLength(1000);
        builder.Property(m => m.EntryDecision).HasMaxLength(500);
        builder.Property(m => m.DecidedByFullName).HasMaxLength(200);
        builder.Property(m => m.DecisionReason).HasMaxLength(1000);

        builder
            .HasOne<Counterparty>()
            .WithMany()
            .HasForeignKey(m => new { m.TenantId, m.CounterpartyId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // One review per (card as it read, entry as it read — by content, never by MASAK's positional row number): two
        // screenings racing open one row, the second finds it (FreezeListScreener retries on the violation).
        builder
            .HasIndex(m => new
            {
                m.TenantId,
                m.CounterpartyId,
                m.EntryFingerprint,
                m.CardFingerprint,
            })
            .IsUnique();
        builder.HasIndex(m => new
        {
            m.TenantId,
            m.Status,
            m.Created,
        });
    }
}
