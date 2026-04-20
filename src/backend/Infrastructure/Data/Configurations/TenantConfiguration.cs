using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.Property(t => t.Name).HasMaxLength(200).IsRequired();
        builder.Property(t => t.Description).HasMaxLength(1000);
        builder.Property(t => t.ContactEmail).HasMaxLength(255);
        builder.Property(t => t.ContactPhone).HasMaxLength(50);
        builder.Property(t => t.LogoImageKey).HasMaxLength(500);

        builder.HasIndex(t => t.Name);
        builder.HasIndex(t => t.ContactEmail);

        // Single-column indexes support both ASC and DESC scans (reverse scan)
        builder.HasIndex(t => t.Created);

        builder
            .HasMany(t => t.Users as ICollection<ApplicationUser>)
            .WithOne(u => u.Tenant)
            .HasForeignKey(u => u.TenantId)
            .OnDelete(DeleteBehavior.Restrict); // Soft delete handles cascade

        builder
            .HasMany(t => t.Stores)
            .WithOne(s => s.Tenant)
            .HasForeignKey(s => s.TenantId)
            .OnDelete(DeleteBehavior.Restrict); // Soft delete handles cascade

        // One tenant has exactly ONE subscription (enforced by unique index on TenantId in SubscriptionConfiguration)
        builder
            .HasOne(t => t.Subscription)
            .WithOne()
            .HasForeignKey<Subscription>(s => s.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
