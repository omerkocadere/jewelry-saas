using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class ProductionStageConfiguration : IEntityTypeConfiguration<ProductionStage>
{
    public void Configure(EntityTypeBuilder<ProductionStage> builder)
    {
        builder.Property(s => s.Name).HasMaxLength(ProductionStage.NameMaxLength);
        builder.HasIndex(s => new { s.TenantId, s.Name }).IsUnique();
    }
}
