using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class DhlUploadConfiguration : IEntityTypeConfiguration<DhlUpload>
{
    public void Configure(EntityTypeBuilder<DhlUpload> builder)
    {
        builder.Property(u => u.FileName).HasMaxLength(DhlUpload.FileNameMaxLength);
    }
}
