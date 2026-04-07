using KuyumSmart.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

/// <summary>
/// EF Core configuration for ApplicationUser entity.
/// Configures additional properties not handled by Identity.
/// Note: Tenant relationship is configured in TenantConfiguration.
/// Note: TenantId and IsDeleted indexes are added dynamically in ApplicationDbContext.
/// </summary>
public class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        // String properties
        builder.Property(u => u.FirstName).HasMaxLength(100);
        builder.Property(u => u.LastName).HasMaxLength(100);
        builder.Property(u => u.PreferredLanguage).HasMaxLength(10).IsRequired(false);

        // Identity properties - make non-nullable
        builder.Property(u => u.NormalizedEmail).IsRequired();
        builder.Property(u => u.NormalizedUserName).IsRequired();

        // Map the UserRoles navigation property to the existing Identity relationship.
        // Without this, EF Core creates a second shadow FK 'ApplicationUserId' on AspNetUserRoles
        // alongside the standard 'UserId', resulting in a spurious extra column and index.
        builder.HasMany(u => u.UserRoles).WithOne().HasForeignKey(ur => ur.UserId).IsRequired();
    }
}
