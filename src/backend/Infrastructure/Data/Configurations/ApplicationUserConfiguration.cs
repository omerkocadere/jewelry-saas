using KuyumSmart.Infrastructure.Identity;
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
    }
}
