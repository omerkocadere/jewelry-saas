namespace KuyumSmart.Application.Common.Interfaces.Messaging;

/// <summary>
/// Marker interface for MediatR queries that should be cached by <c>CachingBehaviour</c>.
/// </summary>
/// <remarks>
/// <para><b>CacheKey</b>: Must be unique per distinct query input. Convention: <c>"entity:operation:params"</c>
/// (e.g., <c>"products:list:storeId=5"</c>).</para>
/// <para><b>Tags</b>: Used for group invalidation. When a command mutates an entity,
/// call <c>ICacheService.RemoveByTagAsync("products")</c> to invalidate all cached
/// queries sharing that tag. Return <c>null</c> if tag invalidation is not needed.</para>
/// </remarks>
public interface ICacheableQuery
{
    /// <summary>Unique cache key for this query.</summary>
    string CacheKey { get; }

    /// <summary>Optional TTL override. When null, the global default configured in the caching infrastructure is used.</summary>
    TimeSpan? Expiration => null;

    /// <summary>
    /// Optional tags for group invalidation via <c>RemoveByTagAsync</c>.
    /// Example: <c>["products"]</c> allows invalidating all product-related caches at once.
    /// </summary>
    IReadOnlyCollection<string>? Tags => null;
}
