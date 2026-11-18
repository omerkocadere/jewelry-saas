using KuyumSmart.Application.Common;
using KuyumSmart.Domain.Subscriptions;
using Microsoft.AspNetCore.Http.HttpResults;

namespace KuyumSmart.Api.Endpoints.Admin;

/// <summary>
/// Cache management endpoints for SuperAdmin.
/// Provides tag-based and global cache invalidation.
/// </summary>
public sealed class CacheManagement : IEndpointGroup
{
    /// <summary>The platform's own screens: a platform admin has no tenant and no plan.</summary>
    public static TenantModules RequiredModule => TenantModules.None;

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder.RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder.MapGet(GetTags, "tags").Produces<IReadOnlyList<CacheTagInfo>>();

        groupBuilder.MapDelete(ClearAll, "").Produces(StatusCodes.Status204NoContent);

        groupBuilder.MapDelete(ClearByTag, "tags/{tag}").Produces(StatusCodes.Status204NoContent);
    }

    /// <summary>List registered cache tags</summary>
    /// <remarks>
    /// Returns all registered cache tag names with metadata. Use the 'isTenantScoped' flag to determine whether a tag
    /// requires a tenant prefix ('t:{tenantId}:{tag}') when invalidating.
    /// </remarks>
    internal static Ok<IReadOnlyList<CacheTagInfo>> GetTags() => TypedResults.Ok(CacheTags.GetRegisteredTags());

    /// <summary>Clear entire cache</summary>
    /// <remarks>
    /// Removes all cached entries across all tenants by invalidating the global tag. Use with caution — this causes a
    /// temporary spike in database load.
    /// </remarks>
    internal static async Task<IResult> ClearAll(ICacheService cacheService, CancellationToken cancellationToken)
    {
        await cacheService.RemoveByTagAsync(CacheTags.All, cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>Clear cache by tag</summary>
    /// <remarks>
    /// Removes all cached entries associated with a specific tag. For tenant-scoped tags, use the format
    /// 't:{tenantId}:{tag}' (e.g., 't:5:stores' to clear store cache for tenant 5).
    /// </remarks>
    internal static async Task<IResult> ClearByTag(
        string tag,
        ICacheService cacheService,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(tag))
        {
            return TypedResults.BadRequest("Tag is required.");
        }

        await cacheService.RemoveByTagAsync(tag, cancellationToken);
        return TypedResults.NoContent();
    }
}
