using KuyumSmart.Domain.AiStudio.Studio.Presets;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class AiStudioPresetConfiguration : IEntityTypeConfiguration<AiStudioPreset>
{
    public void Configure(EntityTypeBuilder<AiStudioPreset> builder)
    {
        builder.Property(p => p.Key).HasMaxLength(100).IsRequired();
        builder.HasIndex(p => p.Key).IsUnique();

        builder.Property(p => p.DisplayName).HasMaxLength(150).IsRequired();
        builder.Property(p => p.Description).HasMaxLength(500).IsRequired();
        builder.Property(p => p.ThumbnailKey).HasMaxLength(512);

        // Lean style direction (composer expands it).
        builder.Property(p => p.Surface).HasMaxLength(1000).IsRequired();
        builder.Property(p => p.Lighting).HasMaxLength(1000).IsRequired();
        builder.Property(p => p.Mood).HasMaxLength(500).IsRequired();
        builder.Property(p => p.Avoid).HasMaxLength(1000).IsRequired();

        // RecommendedChannels is a small set of enums → EF primitive collection, stored as a JSON column by
        // convention (.NET 8+). No HasMaxLength needed; the composer/gallery read it back as a list.

        // Picker queries the catalog ordered by group then sort order.
        builder.HasIndex(p => new { p.Group, p.SortOrder });
    }
}
