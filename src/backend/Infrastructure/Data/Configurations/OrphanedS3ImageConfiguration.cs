using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class OrphanedS3ImageConfiguration : IEntityTypeConfiguration<OrphanedS3Image>
{
    public void Configure(EntityTypeBuilder<OrphanedS3Image> builder)
    {
        builder.ToTable("OrphanedS3Images");

        builder.HasKey(o => o.Id);

        builder.Property(o => o.ImageKey).IsRequired().HasMaxLength(500);

        builder.Property(o => o.ErrorCode).HasMaxLength(100);

        builder.Property(o => o.ErrorMessage).HasMaxLength(2000);

        // Indexes
        builder.HasIndex(o => o.ImageKey);
        builder.HasIndex(o => o.ProductId);

        // Filtered index for background job queries (only unprocessed records)
        builder.HasIndex(o => o.IsProcessed).HasFilter("IsProcessed = 0");

        // Composite index for retry job (unprocessed + retry count)
        builder.HasIndex(o => new { o.IsProcessed, o.RetryCount }).HasFilter("IsProcessed = 0 AND RetryCount < 5");
    }
}
