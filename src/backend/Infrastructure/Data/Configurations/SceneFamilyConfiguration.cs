using KuyumSmart.Domain.AiStudio.Studio.Scenes;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class SceneFamilyConfiguration : IEntityTypeConfiguration<SceneFamily>
{
    public void Configure(EntityTypeBuilder<SceneFamily> builder)
    {
        builder.Property(s => s.Key).HasMaxLength(100).IsRequired();
        builder.HasIndex(s => s.Key).IsUnique();

        builder.Property(s => s.DisplayName).HasMaxLength(150).IsRequired();
        builder.Property(s => s.Description).HasMaxLength(500).IsRequired();
        builder.Property(s => s.ThumbnailKey).HasMaxLength(512);

        // Creative content the composer expands (the pools are EF primitive collections → JSON columns by
        // convention, like RecommendedChannels/CompatibleLightModes — no HasMaxLength needed on those).
        builder.Property(s => s.SceneSentence).HasMaxLength(1000).IsRequired();
        builder.Property(s => s.Avoid).HasMaxLength(1000).IsRequired();

        // SortOrder index removed — the picker reads the whole (small) catalog ordered by SortOrder anyway,
        // and a table scan is efficient for sorting at this cardinality (same call as Category.DisplayOrder).
    }
}
