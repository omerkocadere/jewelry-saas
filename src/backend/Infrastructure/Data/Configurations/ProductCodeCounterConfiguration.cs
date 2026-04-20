using KuyumSmart.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class ProductCodeCounterConfiguration : IEntityTypeConfiguration<ProductCodeCounter>
{
    public void Configure(EntityTypeBuilder<ProductCodeCounter> builder)
    {
        builder.HasKey(c => new { c.TenantId, c.CategoryId });
    }
}
