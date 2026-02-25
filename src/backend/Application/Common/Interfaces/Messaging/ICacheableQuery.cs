namespace KuyumSmart.Application.Common.Interfaces.Messaging;

/// <summary>
/// Marker interface for MediatR queries that should be cached by <c>CachingBehaviour</c>.
/// </summary>
/// <remarks>
/// <para><b>CacheKey</b>: Defaults to the query type name (e.g., <c>"GetStoresQuery"</c>).
/// Override for parameterized queries to include distinguishing values
/// (e.g., <c>$"GetTenantReportQuery:store:{StoreId}"</c>).</para>
/// <para><b>Tags</b>: Used for group invalidation via <see cref="CacheTags"/>. Commands that
/// implement <see cref="ICacheInvalidating"/> will have their tags auto-invalidated by
/// <c>CacheInvalidationBehaviour</c> after successful execution.</para>
/// <para><b>Tenant isolation</b>: Queries that also implement <see cref="ITenantScoped"/>
/// get automatic tenant-prefixed CacheKey and Tags (<c>"t:{tenantId}:{value}"</c>)
/// to prevent cross-tenant data leaks. Global data (e.g., categories) should
/// <em>not</em> implement <c>ITenantScoped</c>.</para>
/// </remarks>
public interface ICacheableQuery
{
    /// <summary>
    /// Unique cache key for this query. Defaults to the query type name.
    /// Override only for parameterized queries to include distinguishing values
    /// (e.g., <c>$"GetTenantReportQuery:store:{StoreId}"</c>).
    /// </summary>
    string CacheKey => GetType().Name;

    /// <summary>Optional TTL override. When null, the global default is used (L2: 30 min, L1: 10 min).</summary>
    TimeSpan? Expiration => null;

    /// <summary>
    /// Tags for group invalidation. Use constants from <see cref="CacheTags"/>.
    /// Example: <c>[CacheTags.Stores]</c> allows invalidating all store-related caches at once.
    /// </summary>
    IReadOnlyCollection<string>? Tags => null;
}
