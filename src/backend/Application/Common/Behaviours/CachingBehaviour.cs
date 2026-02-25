namespace KuyumSmart.Application.Common.Behaviours;

/// <summary>
/// MediatR pipeline behaviour that caches query responses marked with <see cref="ICacheableQuery"/>.
/// </summary>
/// <remarks>
/// <para>Uses <see cref="ICacheService.GetOrCreateAsync{T}"/> for stampede-safe caching:
/// concurrent identical queries share a single factory execution.</para>
/// <para>Failed results (<see cref="IOperationResult.IsSuccess"/> == false) are removed
/// immediately to prevent caching error responses.</para>
/// </remarks>
public sealed class CachingBehaviour<TRequest, TResponse>(
    ICacheService cacheService,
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

        var cacheKey = cacheableQuery.CacheKey;

        var response = await cacheService.GetOrCreateAsync(
            cacheKey,
            ct => new ValueTask<TResponse>(next(ct)),
            cacheableQuery.Tags,
            cacheableQuery.Expiration,
            cancellationToken
        );

        // Don't cache failed results — remove immediately so the next request hits the source.
        if (response is IOperationResult { IsSuccess: false })
        {
            try
            {
                await cacheService.RemoveAsync(cacheKey, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to remove non-cacheable response for key {CacheKey}", cacheKey);
            }
        }

        return response;
    }
}
