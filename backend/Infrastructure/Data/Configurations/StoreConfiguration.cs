using KuyumSmart.Domain.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

/// <summary>
/// EF Core configuration for Store entity.
/// </summary>
public class StoreConfiguration : IEntityTypeConfiguration<Store>
{
    public void Configure(EntityTypeBuilder<Store> builder)
    {
        // Primary key
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedOnAdd();

        // String properties
        builder.Property(s => s.Name).HasMaxLength(200).IsRequired();

        builder.Property(s => s.Description).HasMaxLength(1000);

        builder.Property(s => s.Address).HasMaxLength(500);

        builder.Property(s => s.Phone).HasMaxLength(50);

        // Index on IsActive for filtering
        // Note: TenantId and IsDeleted indexes are added dynamically in ApplicationDbContext
        builder.HasIndex(s => s.IsActive);

        // Configure Products relationship
        builder
            .HasMany(s => s.Products)
            .WithOne(p => p.Store)
            .HasForeignKey(p => p.StoreId)
            .OnDelete(DeleteBehavior.Restrict); // Soft delete handles cascade
    }
}
