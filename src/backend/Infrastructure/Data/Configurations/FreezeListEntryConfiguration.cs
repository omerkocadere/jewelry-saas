using KuyumSmart.Domain.Compliance;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class FreezeListEntryConfiguration : IEntityTypeConfiguration<FreezeListEntry>
{
    public void Configure(EntityTypeBuilder<FreezeListEntry> builder)
    {
        // Free text as MASAK publishes it; the identity column and the other names run to paragraphs.
        builder.Property(e => e.FullName).HasMaxLength(1000).IsRequired();
        builder.Property(e => e.Nationality).HasMaxLength(500);
        builder.Property(e => e.OtherNationality).HasMaxLength(500);
        builder.Property(e => e.BirthDate).HasMaxLength(500);
        builder.Property(e => e.BirthPlace).HasMaxLength(1000);
        builder.Property(e => e.MotherName).HasMaxLength(500);
        builder.Property(e => e.FatherName).HasMaxLength(500);
        builder.Property(e => e.Organization).HasMaxLength(1000);
        builder.Property(e => e.Decision).HasMaxLength(500);
        builder.HasIndex(e => e.SourceNumber).IsUnique();
    }
}
