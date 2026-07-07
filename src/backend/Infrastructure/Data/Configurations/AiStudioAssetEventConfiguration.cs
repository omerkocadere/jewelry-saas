using KuyumSmart.Domain.AiStudio.Studio.Events;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class AiStudioAssetEventConfiguration : IEntityTypeConfiguration<AiStudioAssetEvent>
{
    public void Configure(EntityTypeBuilder<AiStudioAssetEvent> builder)
    {
        // Append-only analytics facts. AssetId/JobId are deliberate plain scalars (no FK/navigation):
        // the log must outlive the rows it observes (assets soft-delete today, may purge someday).
        builder.Property(e => e.SceneKey).HasMaxLength(100);
        // Snapshot clauses mirror their source caps: recipe fields are short prompt sentences.
        builder.Property(e => e.Placement).HasMaxLength(500);
        builder.Property(e => e.Palette).HasMaxLength(500);
        builder.Property(e => e.Props).HasMaxLength(500);
        builder.Property(e => e.Lighting).HasMaxLength(1000);

        // The stats query groups by a dimension filtered on EventType; scene is the primary dimension.
        builder.HasIndex(e => new { e.EventType, e.SceneKey });
        // Date-range filtering for the stats screen.
        builder.HasIndex(e => e.OccurredAt);
    }
}
