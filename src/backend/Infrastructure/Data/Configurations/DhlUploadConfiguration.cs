using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class DhlUploadConfiguration : IEntityTypeConfiguration<DhlUpload>
{
    public void Configure(EntityTypeBuilder<DhlUpload> builder)
    {
        builder.Property(u => u.FileName).HasMaxLength(DhlUpload.FileNameMaxLength);

        // A JSON array read and written whole with the row: the rows a report could not read are a handful, never
        // queried by. An upload older than the column named none.
        builder.PrimitiveCollection(u => u.UnreadTrackingNumbers).HasDefaultValueSql("N'[]'");
    }
}
