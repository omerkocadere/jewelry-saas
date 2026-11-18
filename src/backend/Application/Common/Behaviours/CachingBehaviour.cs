using KuyumSmart.Application.Common.Interfaces.Tenancy;

namespace KuyumSmart.Application.Common.Behaviours;

/// <summary>
/// MediatR pipeline behaviour that caches query responses marked with <see cref="ICacheableQuery"/>.
/// </summary>
/// <remarks>
/// <para>Uses <see cref="ICacheService.GetOrCreateAsync{T}"/> for stampede-safe caching:
/// concurrent identical queries share a single factory execution.</para>
/// <para>Failed results (<see cref="IOperationResult.IsSuccess"/> == false) are never cached —
/// the factory throws a sentinel exception to bypass cache storage entirely.</para>
/// <para><b>Tenant isolation</b>: When the query also implements <see cref="ITenantScoped"/>,
/// CacheKey and Tags are auto-prefixed with <c>"t:{tenantId}:"</c>, the data scope's tenant — the tenant
/// whose rows the handler reads, which is not always the session's (a TV's board, a runner scope).
/// The symmetric <see cref="CacheInvalidationBehaviour{TRequest, TResponse}"/> applies the same
/// prefix when invalidating tenant-scoped caches.</para>
/// <para><b>Global tag</b>: Every cached entry receives the <see cref="CacheTags.All"/> tag,
/// enabling SuperAdmin to clear the entire cache via <c>RemoveByTagAsync("all")</c>.</para>
/// </remarks>
public sealed partial class CachingBehaviour<TRequest, TResponse>(
    ICacheService cacheService,
    IDataScope dataScope,
    ILogger<CachingBehaviour<TRequest, TResponse>> logger
) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : class
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken
    )
    {
        if (request is not ICacheableQuery cacheableQuery)
        {
            return await next(cancellationToken);
        }

        var isTenantScoped = request is ITenantScoped;
        var tenantId = isTenantScoped ? dataScope.Current.TenantId : null;

        // A scope with no tenant — a SuperAdmin's request in the platform scope — skips caching for
        // tenant-scoped queries rather than store a result under an unprefixed key that could bleed
        // across tenants. A tenant's user never gets here without one: TenantValidationBehaviour
        // (earlier in the pipeline) refuses the request first.
        if (isTenantScoped && !tenantId.HasValue)
        {
            LogSkippingCacheDueToMissingTenant(typeof(TRequest).Name);
            return await next(cancellationToken);
        }

        // Prefix key and tags with tenant context when the query is tenant-scoped.
        string PrefixTag(string tag) => isTenantScoped ? CacheTags.ForTenant(tenantId.GetValueOrDefault(), tag) : tag;

        var cacheKey = PrefixTag(cacheableQuery.CacheKey);

        // Build effective tags: tenant-prefixed query tags + always include "all" for global clear.
        IReadOnlyCollection<string> effectiveTags = cacheableQuery.Tags is { Count: > 0 } queryTags
            ? [CacheTags.All, .. queryTags.Select(PrefixTag)]
            : [CacheTags.All];

        try
        {
            return await cacheService.GetOrCreateAsync(
                cacheKey,
                async ct =>
                {
                    var result = await next(ct);

                    // Never cache failed results — throw sentinel to bypass cache storage.
                    if (result is IOperationResult { IsSuccess: false })
                        throw new CacheSkipException(result);

                    return result;
                },
                effectiveTags,
                cacheableQuery.Expiration,
                cancellationToken
            );
        }
        catch (CacheSkipException ex)
        {
            return ex.Response;
        }
    }

    /// <summary>
    /// Sentinel exception thrown inside the cache factory to prevent HybridCache
    /// from storing failed results. Caught immediately after <see cref="ICacheService.GetOrCreateAsync{T}"/>.
    /// </summary>
    /// <remarks>
    /// Intentionally <c>private</c>: this is an internal control-flow signal, not a real error condition.
    /// It never escapes <see cref="CachingBehaviour{TRequest,TResponse}"/>, so S3871 does not apply.
    /// </remarks>
    [LoggerMessage(
        LogLevel.Debug,
        "Skipping cache for tenant-scoped query {QueryType}: the data scope names no tenant."
    )]
    private partial void LogSkippingCacheDueToMissingTenant(string queryType);

#pragma warning disable S3871 // Intentionally private sentinel — never escapes this class
    private sealed class CacheSkipException(TResponse response) : Exception
#pragma warning restore S3871
    {
        public TResponse Response { get; } = response;
    }
}
