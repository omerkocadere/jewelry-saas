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

        // The days the report covered: both ends or neither, the first not after the last (DhlReportRange). An upload
        // older than the journal named none.
        builder.ToTable(table =>
            table.HasCheckConstraint(
                "CK_DhlUploads_Range",
                $"([{nameof(DhlUpload.RangeFrom)}] IS NULL AND [{nameof(DhlUpload.RangeTo)}] IS NULL) "
                    + $"OR ([{nameof(DhlUpload.RangeFrom)}] IS NOT NULL AND [{nameof(DhlUpload.RangeTo)}] IS NOT NULL "
                    + $"AND [{nameof(DhlUpload.RangeFrom)}] <= [{nameof(DhlUpload.RangeTo)}])"
            )
        );
    }
}
