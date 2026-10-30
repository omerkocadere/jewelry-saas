using Microsoft.EntityFrameworkCore.Metadata;

namespace KuyumSmart.Infrastructure.Data.ModelConfiguration;

/// <summary>
/// The one index the model adds by marker interface rather than by configuration: <c>TenantId</c> on every tenant
/// entity that nothing else lets SQL Server seek by tenant.
/// </summary>
internal static class EntityIndexConventions
{
    /// <summary>
    /// Adds a single-column <c>TenantId</c> index to every <see cref="ITenantEntity"/> and
    /// <see cref="IMayBelongToTenant"/> entity unless a key or an unfiltered index already leads with <c>TenantId</c>.
    /// </summary>
    /// <remarks>
    /// <para>Runs after the per-entity configurations, so every key and index they declared is visible here. Any of
    /// them that leads with <c>TenantId</c> serves the tenant filter's <c>WHERE TenantId = @t</c> as a left prefix: a
    /// composite primary key (<c>(TenantId, InspirationId)</c>), the alternate key a composite foreign key targets
    /// (<c>(TenantId, Id)</c>), a unique or plain composite index. EF keeps keys apart from indexes in its metadata, so
    /// both are asked. A <em>filtered</em> index does not count: it holds only its predicate's rows, so it cannot serve
    /// the filter for the others.</para>
    /// <para>There is no automatic <c>IsDeleted</c> index: a lone flag seldom narrows a read, yet every write maintains
    /// it (#239). Where a statement was measured to read more without one, its table declares the index in its own
    /// configuration and names the statement.</para>
    /// </remarks>
    public static ModelBuilder ApplyAutomaticIndexes(this ModelBuilder modelBuilder)
    {
        foreach (var entity in modelBuilder.Model.GetEntityTypes().ToList())
        {
            // Both markers expose a TenantId column; the index is identical.
            if (
                !typeof(ITenantEntity).IsAssignableFrom(entity.ClrType)
                && !typeof(IMayBelongToTenant).IsAssignableFrom(entity.ClrType)
            )
                continue;

            var tenantLeads =
                entity.GetKeys().Any(key => LeadsWithTenant(key.Properties))
                || entity.GetIndexes().Any(index => LeadsWithTenant(index.Properties) && index.GetFilter() is null);

            if (!tenantLeads)
                modelBuilder.Entity(entity.ClrType).HasIndex(nameof(ITenantEntity.TenantId));
        }

        return modelBuilder;
    }

    private static bool LeadsWithTenant(IReadOnlyList<IMutableProperty> properties) =>
        properties[0].Name == nameof(ITenantEntity.TenantId);
}
