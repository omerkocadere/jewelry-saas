using KuyumSmart.Domain.AiStudio.Studio.Inspirations;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class AiStudioInspirationFavoriteConfiguration : IEntityTypeConfiguration<AiStudioInspirationFavorite>
{
    public void Configure(EntityTypeBuilder<AiStudioInspirationFavorite> builder)
    {
        // The pair IS the identity — no surrogate id. "One star per tenant per inspiration" becomes a database
        // guarantee, and star/unstar stays a plain Add/Remove.
        builder.HasKey(f => new { f.TenantId, f.InspirationId });

        builder.Property(f => f.FavoritedAt).IsRequired();

        // IsRequired(false) per docs/platform/EF-GLOBAL-QUERY-FILTER-WARNING.md: the principal (AiStudioInspiration)
        // carries a SoftDelete filter, this dependent does not. Cascade because a star is worthless without its
        // inspiration — and a hard-deleted inspiration should take its stars with it.
        builder
            .HasOne(f => f.Inspiration)
            .WithMany(i => i.Favorites)
            .HasForeignKey(f => f.InspirationId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
