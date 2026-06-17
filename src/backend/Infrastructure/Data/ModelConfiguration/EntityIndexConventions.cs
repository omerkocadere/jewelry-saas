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
    /// Runs <em>after</em> the per-entity configurations are applied, so any explicit composite index a
    /// configuration already declared is visible here. The single-column <c>TenantId</c> index is therefore
    /// skipped when a <em>non-filtered</em> composite index already leads with <c>TenantId</c> (e.g.
    /// <c>{TenantId, Created}</c>): the composite serves a bare <c>WHERE TenantId = @t</c> seek as a left-prefix,
    /// so the extra single-column index would be pure write overhead with no read benefit. A <em>filtered</em>
    /// leading-TenantId index (e.g. <c>{TenantId, StoreId} WHERE StoreId IS NOT NULL</c>) does NOT count — it
    /// only covers the filtered subset, so it cannot serve the tenant filter for excluded rows; those entities
    /// still need the full single-column index.
    /// </summary>
    public static ModelBuilder ApplyAutomaticIndexes(this ModelBuilder modelBuilder)
    {
        foreach (var clrType in modelBuilder.Model.GetEntityTypes().Select(entityType => entityType.ClrType))
        {
            if (typeof(ISoftDeletable).IsAssignableFrom(clrType))
            {
                modelBuilder.Entity(clrType).HasIndex(nameof(ISoftDeletable.IsDeleted));
            }

            // Both ITenantEntity and IMayBelongToTenant expose a TenantId column; the index is identical.
            if (typeof(ITenantEntity).IsAssignableFrom(clrType) || typeof(IMayBelongToTenant).IsAssignableFrom(clrType))
            {
                var entityBuilder = modelBuilder.Entity(clrType);

                // Skip the redundant single-column index only if a NON-filtered composite already leads with
                // TenantId. A filtered index covers just its predicate's rows, so it can't replace the full
                // tenant-seek index (GetFilter() is non-null for filtered indexes).
                var hasLeadingTenantIndex = entityBuilder
                    .Metadata.GetIndexes()
                    .Any(index =>
                        index.Properties[0].Name == nameof(ITenantEntity.TenantId) && index.GetFilter() is null
                    );

                if (!hasLeadingTenantIndex)
                {
                    entityBuilder.HasIndex(nameof(ITenantEntity.TenantId));
                }
            }
        }

        return modelBuilder;
    }
}
