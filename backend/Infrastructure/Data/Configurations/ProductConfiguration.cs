using KuyumSmart.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        // Primary key
        builder.Property(p => p.Id).ValueGeneratedOnAdd();

        // String properties
        builder.Property(p => p.Code).HasMaxLength(100).IsRequired();
        builder.Property(p => p.Purity).HasMaxLength(50).IsRequired();
        builder.Property(p => p.Category).HasMaxLength(100).IsRequired();
        builder.Property(p => p.Image).HasMaxLength(500);
        builder.Property(p => p.ShortCode).HasMaxLength(50).IsRequired();
        builder.Property(p => p.Description).HasMaxLength(500);

        // Decimal properties with precision
        builder.Property(p => p.WeightInGrams).HasPrecision(18, 3);
        builder.Property(p => p.PureWeight).HasPrecision(18, 3);
        builder.Property(p => p.UnitPrice).HasPrecision(18, 2);

        // Indexes for performance (TenantId and IsDeleted added dynamically)
        builder.HasIndex(p => p.Code);
        builder.HasIndex(p => p.ShortCode);
        builder.HasIndex(p => p.StoreId);

        // Configure Tenant relationship (denormalized for query performance)
        builder.HasOne(p => p.Tenant).WithMany().HasForeignKey(p => p.TenantId).OnDelete(DeleteBehavior.Restrict);

        // Configure Store relationship
        builder
            .HasOne(p => p.Store)
            .WithMany(s => s.Products)
            .HasForeignKey(p => p.StoreId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
