using KuyumSmart.Domain.AiStudio.Studio.Events;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class AiStudioAssetEventConfiguration : IEntityTypeConfiguration<AiStudioAssetEvent>
{
    public void Configure(EntityTypeBuilder<AiStudioAssetEvent> builder)
    {
        // Append-only analytics facts. AssetId/JobId are deliberate plain scalars (no FK/navigation):
        // the log must outlive the rows it observes (assets soft-delete today, may purge someday).
        // CreativeDirectionKey mirrors the asset's own cap (stable key, not an FK).
        builder.Property(e => e.CreativeDirectionKey).HasMaxLength(64).IsRequired();

        // The stats query groups by a dimension filtered on EventType; creative direction is the primary dimension.
        builder.HasIndex(e => new { e.EventType, e.CreativeDirectionKey });
        // Date-range filtering for the stats screen.
        builder.HasIndex(e => e.OccurredAt);
    }
}
