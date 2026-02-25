using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Common;
using KuyumSmart.Application.Common.Interfaces;
using Microsoft.AspNetCore.Http.HttpResults;

namespace KuyumSmart.Api.Endpoints.Admin;

/// <summary>
/// Cache management endpoints for SuperAdmin.
/// Provides tag-based and global cache invalidation.
/// </summary>
public sealed class CacheManagement : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .WithDescription("Cache management endpoints for SuperAdmin.")
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapGet(GetTags, "tags")
            .WithSummary("List registered cache tags")
            .WithDescription(
                "Returns all registered cache tag names with metadata. "
                    + "Use the 'isTenantScoped' flag to determine whether a tag requires "
                    + "a tenant prefix ('t:{tenantId}:{tag}') when invalidating."
            )
            .Produces<IReadOnlyList<CacheTagInfo>>();

        groupBuilder
            .MapDelete(ClearAll, "")
            .WithSummary("Clear entire cache")
            .WithDescription(
                "Removes all cached entries across all tenants by invalidating the global tag. "
                    + "Use with caution — this causes a temporary spike in database load."
            )
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        groupBuilder
            .MapDelete(ClearByTag, "tags/{tag}")
            .WithSummary("Clear cache by tag")
            .WithDescription(
                "Removes all cached entries associated with a specific tag. "
                    + "For tenant-scoped tags, use the format 't:{tenantId}:{tag}' "
                    + "(e.g., 't:5:stores' to clear store cache for tenant 5)."
            )
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }

    private static Ok<IReadOnlyList<CacheTagInfo>> GetTags() => TypedResults.Ok(CacheTags.GetRegisteredTags());

    private static async Task<IResult> ClearAll(ICacheService cacheService, CancellationToken cancellationToken)
    {
        await cacheService.RemoveByTagAsync(CacheTags.All, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> ClearByTag(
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
