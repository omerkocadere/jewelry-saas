using KuyumSmart.Domain.PriceScreens;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class PriceScreenConfiguration : IEntityTypeConfiguration<PriceScreen>
{
    public void Configure(EntityTypeBuilder<PriceScreen> builder)
    {
        builder.Property(s => s.Name).HasMaxLength(100);
        builder.Property(s => s.Announcement).HasMaxLength(280);

        // A primitive collection: EF stores it as a JSON array in one column. The list is read whole with
        // the screen and never queried into, so a child table would be a join for nothing.
        builder.PrimitiveCollection(s => s.VisibleAssets).HasMaxLength(4000);

        builder
            .HasOne(s => s.Store)
            .WithMany()
            .HasForeignKey(s => new { s.TenantId, s.StoreId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // The admin list filters by tenant and shows the branch; the composite also serves a bare
        // WHERE TenantId = @t as its left prefix, so EntityIndexConventions adds no standalone one.
        builder.HasIndex(s => new { s.TenantId, s.StoreId });
    }
}
