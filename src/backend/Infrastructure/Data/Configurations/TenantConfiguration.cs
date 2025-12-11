using KuyumSmart.Domain.Tenants;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

/// <summary>
/// EF Core configuration for Tenant entity.
/// </summary>
public class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        // Primary key
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedOnAdd();

        // String properties
        builder.Property(t => t.Name).HasMaxLength(200).IsRequired();

        builder.Property(t => t.Description).HasMaxLength(1000);

        builder.Property(t => t.ContactEmail).HasMaxLength(255);

        builder.Property(t => t.ContactPhone).HasMaxLength(50);

        // Indexes for filtering and search
        builder.HasIndex(t => t.IsActive);
        builder.HasIndex(t => t.Name); // Improves scan performance even with Contains
        builder.HasIndex(t => t.ContactEmail); // Improves scan performance even with Contains

        // Configure Users relationship (IUser → ApplicationUser)
        builder
            .HasMany(t => t.Users as ICollection<ApplicationUser>)
            .WithOne(u => u.Tenant)
            .HasForeignKey(u => u.TenantId)
            .OnDelete(DeleteBehavior.Restrict); // Soft delete handles cascade

        // Configure Stores relationship
        builder
            .HasMany(t => t.Stores)
            .WithOne(s => s.Tenant)
            .HasForeignKey(s => s.TenantId)
            .OnDelete(DeleteBehavior.Restrict); // Soft delete handles cascade
    }
}
