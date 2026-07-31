using KuyumSmart.Domain.AiStudio.Studio.Directions;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class CreativeDirectionConfiguration : IEntityTypeConfiguration<CreativeDirection>
{
    public void Configure(EntityTypeBuilder<CreativeDirection> builder)
    {
        builder.Property(d => d.Key).HasMaxLength(64).IsRequired();
        builder.HasIndex(d => d.Key).IsUnique();
        builder.Property(d => d.DisplayName).HasMaxLength(128).IsRequired();
        builder.Property(d => d.Description).HasMaxLength(512).IsRequired();
        builder.Property(d => d.DirectionSentence).HasMaxLength(1024).IsRequired();
        builder.Property(d => d.Avoid).HasMaxLength(512).IsRequired();
        builder.Property(d => d.ThumbnailKey).HasMaxLength(512);
    }
}
