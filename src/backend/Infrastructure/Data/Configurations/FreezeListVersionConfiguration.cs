using KuyumSmart.Domain.Compliance;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class FreezeListVersionConfiguration : IEntityTypeConfiguration<FreezeListVersion>
{
    public void Configure(EntityTypeBuilder<FreezeListVersion> builder)
    {
        builder.Property(v => v.ContentHash).HasMaxLength(64).IsUnicode(false).IsRequired();
    }
}
