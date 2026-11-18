using KuyumSmart.Application.Common.Interfaces.Tenancy;

namespace KuyumSmart.Application.Common.Behaviours;

/// <summary>
/// MediatR pipeline behaviour that automatically invalidates cache tags after a successful command.
/// Symmetric counterpart to <see cref="CachingBehaviour{TRequest, TResponse}"/> (read ↔ write).
/// </summary>
/// <remarks>
/// <para><b>Execution order:</b> Runs the handler first (<c>next()</c>), then inspects the result.
/// Cache invalidation only occurs when the result is successful
/// (<see cref="IOperationResult.IsSuccess"/> == <c>true</c>).</para>
/// <para><b>Tenant isolation:</b> When the command implements both <see cref="ICacheInvalidating"/>
/// and <see cref="ITenantScoped"/>, tags are auto-prefixed with <c>"t:{tenantId}:"</c>, the data
/// scope's tenant, to match the prefix applied by <see cref="CachingBehaviour{TRequest, TResponse}"/>.</para>
/// </remarks>
public sealed partial class CacheInvalidationBehaviour<TRequest, TResponse>(
    ICacheService cacheService,
    IDataScope dataScope,
    ILogger<CacheInvalidationBehaviour<TRequest, TResponse>> logger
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
        if (request is not ICacheInvalidating invalidating)
        {
            return await next(cancellationToken);
        }

        var response = await next(cancellationToken);

        // Invalidate only on explicit operation success (fail-closed).
        if (response is not IOperationResult { IsSuccess: true })
        {
            return response;
        }

        var tags = invalidating.InvalidationTags;
        if (tags is not { Count: > 0 })
        {
            return response;
        }

        var isTenantScoped = request is ITenantScoped;
        var tenantId = isTenantScoped ? dataScope.Current.TenantId : null;

        // Defense-in-depth: never fall back to global tags for tenant-scoped requests.
        if (isTenantScoped && !tenantId.HasValue)
        {
            LogSkippingInvalidationDueToMissingTenant(typeof(TRequest).Name);
            return response;
        }

        foreach (var tag in tags)
        {
            var effectiveTag = isTenantScoped ? CacheTags.ForTenant(tenantId!.Value, tag) : tag;

            try
            {
                await cacheService.RemoveByTagAsync(effectiveTag, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Log but don't fail — cache invalidation is best-effort, not transactional.
                LogCacheInvalidationFailed(ex, effectiveTag, typeof(TRequest).Name);
            }
        }

        return response;
    }

    [LoggerMessage(
        LogLevel.Warning,
        "Skipping cache invalidation for tenant-scoped request {RequestType}: the data scope names no tenant."
    )]
    private partial void LogSkippingInvalidationDueToMissingTenant(string requestType);

    [LoggerMessage(LogLevel.Warning, "Failed to invalidate cache tag {Tag} for {RequestType}")]
    private partial void LogCacheInvalidationFailed(Exception exception, string tag, string requestType);
}
