using System.Linq.Expressions;

namespace KuyumSmart.Infrastructure.Data.ModelConfiguration;

/// <summary>
/// Builds the EF Core 10 named global query filters used by <c>ApplicationDbContext</c>:
/// <list type="bullet">
///   <item><description><see cref="QueryFilters.SoftDelete"/> for every <see cref="ISoftDeletable"/> entity.</description></item>
///   <item><description><see cref="QueryFilters.Tenant"/> for every <see cref="ITenantEntity"/> / <see cref="IMayBelongToTenant"/> entity.</description></item>
/// </list>
/// </summary>
/// <remarks>
/// <para><b>The tenant filter is one equality, <c>e.TenantId == TenantId</c>.</b> Its SQL is <c>[TenantId] =
/// @tenant</c>, which every index that starts with <c>TenantId</c> can seek. A scope that names no tenant matches no
/// tenant's row; the one read across tenants is <c>AcrossTenants()</c>, in the platform scope.</para>
///
/// <para><b>The accounts take the same comparison</b> on their nullable column, and EF's null semantics turn a null
/// tenant into <c>TenantId IS NULL</c>: a scope with no tenant reads the platform's accounts, and no tenant's.</para>
/// </remarks>
internal static class QueryFilterConventions
{
    /// <summary>
    /// Walks every entity in the model and attaches the standard soft-delete + tenant filters
    /// to those that implement the relevant marker interfaces. Entities that already declare a
    /// query filter (e.g. via their own <c>IEntityTypeConfiguration</c>) are left untouched so
    /// custom filters are never silently overridden.
    /// </summary>
    /// <param name="modelBuilder">The EF model builder.</param>
    /// <param name="currentTenantIdAccessor">
    /// Expression that resolves the current tenant id at query-translation time. <b>Must</b> be a
    /// member access on a stable instance whose value can change per request — typically the
    /// owning <c>DbContext</c>, e.g. <c>() =&gt; CurrentTenantId</c>. Anything else (a static
    /// method call, a captured local, a <c>HttpContext</c> dereference) will be inlined into the
    /// model at build time and freeze for the lifetime of the context type, silently breaking
    /// per-request tenant isolation. A <c>null</c> result names no tenant, so a tenant's row never matches it.
    /// </param>
    public static ModelBuilder ApplyGlobalQueryFilters(
        this ModelBuilder modelBuilder,
        Expression<Func<int?>> currentTenantIdAccessor
    )
    {
        ArgumentNullException.ThrowIfNull(currentTenantIdAccessor);
        var currentTenantIdExpression = currentTenantIdAccessor.Body;

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            BuildQueryFilters(modelBuilder, entityType, currentTenantIdExpression);
        }

        return modelBuilder;
    }

    private static void BuildQueryFilters(
        ModelBuilder modelBuilder,
        Microsoft.EntityFrameworkCore.Metadata.IMutableEntityType entityType,
        Expression currentTenantIdExpression
    )
    {
        var clrType = entityType.ClrType;
        var isSoftDeletable = typeof(ISoftDeletable).IsAssignableFrom(clrType);
        var isTenantEntity = typeof(ITenantEntity).IsAssignableFrom(clrType);
        var isMayBelongToTenant = typeof(IMayBelongToTenant).IsAssignableFrom(clrType) && !isTenantEntity;

        if (!isSoftDeletable && !isTenantEntity && !isMayBelongToTenant)
            return;

        // Skip per-named-filter rather than per-entity so a custom filter added by an
        // IEntityTypeConfiguration<T> never silently strips the standard SoftDelete or
        // TenantFilter (which would silently disable tenant isolation for that entity).
        var declared = entityType.GetDeclaredQueryFilters();
        var hasSoftDelete = declared.Any(f => f.Key == QueryFilters.SoftDelete);
        var hasTenantFilter = declared.Any(f => f.Key == QueryFilters.Tenant);

        var parameter = Expression.Parameter(clrType, "e");
        var entityBuilder = modelBuilder.Entity(clrType);

        if (isSoftDeletable && !hasSoftDelete)
        {
            // Filter: !e.IsDeleted
            var notDeleted = Expression.Not(Expression.Property(parameter, nameof(ISoftDeletable.IsDeleted)));
            entityBuilder.HasQueryFilter(QueryFilters.SoftDelete, Expression.Lambda(notDeleted, parameter));
        }

        if ((isTenantEntity || isMayBelongToTenant) && !hasTenantFilter)
        {
            // Filter: e.TenantId == TenantId. A required column is widened to int? to meet the accessor.
            Expression tenantId = Expression.Property(parameter, nameof(ITenantEntity.TenantId));
            if (tenantId.Type != typeof(int?))
                tenantId = Expression.Convert(tenantId, typeof(int?));

            var sameTenant = Expression.Equal(tenantId, currentTenantIdExpression);
            entityBuilder.HasQueryFilter(QueryFilters.Tenant, Expression.Lambda(sameTenant, parameter));
        }
    }
}
