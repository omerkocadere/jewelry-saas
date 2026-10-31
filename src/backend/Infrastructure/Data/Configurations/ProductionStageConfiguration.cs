using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class ProductionStageConfiguration : IEntityTypeConfiguration<ProductionStage>
{
    public void Configure(EntityTypeBuilder<ProductionStage> builder)
    {
        builder.Property(s => s.Name).HasMaxLength(ProductionStage.NameMaxLength);
        builder.HasIndex(s => new { s.TenantId, s.Name }).IsUnique();

        // The order pieces standing on it carry this tenant and are held to it by the pair.
        builder.HasAlternateKey(s => new { s.TenantId, s.Id });
    }
}
