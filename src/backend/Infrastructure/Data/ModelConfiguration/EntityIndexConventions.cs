using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Infrastructure.Data.ModelConfiguration;

/// <summary>
/// Conventions that add framework-wide indexes to entities based on the marker interfaces they
/// implement. Centralizes performance-critical indexing rules so individual
/// <c>IEntityTypeConfiguration&lt;T&gt;</c> classes do not need to repeat them.
/// </summary>
internal static class EntityIndexConventions
{
    /// <summary>
    /// Adds default performance indexes for every entity in the model:
    /// <list type="bullet">
    ///   <item><description><c>IsDeleted</c> on every <see cref="ISoftDeletable"/> entity.</description></item>
    ///   <item><description><c>TenantId</c> on every <see cref="ITenantEntity"/> entity (required FK).</description></item>
    ///   <item><description><c>TenantId</c> on every <see cref="IMayBelongToTenant"/> entity (nullable FK), unless it also implements <see cref="ITenantEntity"/>.</description></item>
    /// </list>
    /// </summary>
    public static ModelBuilder ApplyAutomaticIndexes(this ModelBuilder modelBuilder)
    {
        foreach (var clrType in modelBuilder.Model.GetEntityTypes().Select(entityType => entityType.ClrType))
        {
            if (typeof(ISoftDeletable).IsAssignableFrom(clrType))
            {
                modelBuilder.Entity(clrType).HasIndex(nameof(ISoftDeletable.IsDeleted));
            }

            if (typeof(ITenantEntity).IsAssignableFrom(clrType))
            {
                modelBuilder.Entity(clrType).HasIndex(nameof(ITenantEntity.TenantId));
                continue;
            }

            if (typeof(IMayBelongToTenant).IsAssignableFrom(clrType))
            {
                modelBuilder.Entity(clrType).HasIndex(nameof(IMayBelongToTenant.TenantId));
            }
        }

        return modelBuilder;
    }
}
