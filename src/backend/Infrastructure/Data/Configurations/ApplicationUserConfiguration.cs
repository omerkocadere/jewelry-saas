using KuyumSmart.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

/// <summary>
/// EF Core configuration for ApplicationUser entity.
/// Configures additional properties not handled by Identity.
/// Note: Tenant relationship is configured in TenantConfiguration.
/// Note: the TenantId index is added by EntityIndexConventions.
/// </summary>
public sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        // String properties
        builder.Property(u => u.FirstName).HasMaxLength(100);
        builder.Property(u => u.LastName).HasMaxLength(100);
        builder.Property(u => u.PreferredLanguage).HasMaxLength(10);

        // Identity properties - make non-nullable
        builder.Property(u => u.Email).IsRequired();
        builder.Property(u => u.NormalizedEmail).IsRequired();
        builder.Property(u => u.NormalizedUserName).IsRequired();

        // Map the UserRoles navigation property to the existing Identity relationship.
        // Without this, EF Core creates a second shadow FK 'ApplicationUserId' on AspNetUserRoles
        // alongside the standard 'UserId', resulting in a spurious extra column and index.
        builder.HasMany(u => u.UserRoles).WithOne().HasForeignKey(ur => ur.UserId).IsRequired();

        // SessionVersion: monotonically-increasing counter for concurrent-session detection.
        // Incremented on every successful login; stored as "sv" claim in the auth cookie.
        builder.Property(u => u.SessionVersion).HasDefaultValue(0L);

        // Composite index for tenant-scoped store queries (e.g. "all users in store Y of tenant X").
        // Filtered to exclude TenantAdmin/SuperAdmin rows where StoreId IS NULL.
        // Note: the auto-added TenantId standalone index (added by EntityIndexConventions) is NOT
        // removed — this composite index supplements it for store-scoped lookups only.
        builder.HasIndex(u => new { u.TenantId, u.StoreId }).HasFilter("[StoreId] IS NOT NULL");

        // The platform's user count (UserStatisticsService.CountAllUsersAsync) seeks this: 2 logical reads on
        // KuyumSmartTest, 6 for the table without it (#239).
        builder.HasIndex(u => u.IsDeleted);
    }
}
