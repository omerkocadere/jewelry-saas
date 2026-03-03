using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.GetDeletedProducts;

/// <summary>
/// Query to retrieve products in trash (Deleted state) for restoration or permanent deletion.
/// </summary>
/// <remarks>
/// Returns products where:
/// - State = Deleted
/// - IsDeleted = false (not permanently deleted yet)
/// - Can be restored within 30-day retention period
/// - Includes remaining days until auto-deletion
/// </remarks>
public sealed record GetDeletedProductsQuery : QueryParamsBase, IQuery<PaginatedList<DeletedProductDto>>
{
    public int? StoreId { get; init; }
    public string? TenantName { get; init; }
}

internal sealed class GetDeletedProductsQueryHandler(
    IApplicationDbContext context,
    TimeProvider timeProvider,
    IS3ImageService s3ImageService,
    ILocalizer localizer
) : IQueryHandler<GetDeletedProductsQuery, PaginatedList<DeletedProductDto>>
{
    public async Task<Result<PaginatedList<DeletedProductDto>>> Handle(
        GetDeletedProductsQuery request,
        CancellationToken cancellationToken
    )
    {
        var now = timeProvider.GetUtcNow();
        var retentionPeriodDays = 30;
        var cutoffDate = now.AddDays(-retentionPeriodDays);

        // Query products in Deleted state within retention period (30 days)
        // Products older than 30 days should be permanently deleted by background job
        var paginatedResult = await context
            .Products.OrderByDescending(p => p.TrashedAt) // Most recent first
            .Include(p => p.Category)
            .Include(p => p.Store)
            .Include(p => p.Images)
            .OnlyTrashed() // Centralized: Include only Deleted products (see ProductQueryExtensions)
            .Where(p => p.TrashedAt.HasValue && p.TrashedAt.Value > cutoffDate)
            .WhereIf(request.StoreId, p => p.StoreId == request.StoreId!.Value)
            .WhereIf(request.SearchTerm, p => p.Code.Contains(request.SearchTerm!))
            .WhereIf(request.TenantName, p => p.Tenant != null && p.Tenant.Name.StartsWith(request.TenantName!)) // SuperAdmin search (Name is unique + indexed, prefix match for consistency)
            .OrderBy(request.OrderBy ?? "Created desc")
            .Select(p => new DeletedProductDto
            {
                Id = p.Id,
                Code = p.Code,
                CategoryCode = p.Category!.Code,
                CategoryName = p.Category!.Name,
                // store the ImageKey for now; we'll convert to full URL after query
                MainImageUrl = p.Images.OrderBy(i => i.DisplayOrder).Select(i => i.ImageKey).FirstOrDefault(),
                StoreName = p.Store!.Name,
                // Use TotalDays with Ceiling for accurate retention period
                // Example: Trashed at 23:59 → Next day = 1 day passed, 29 remaining (not 30)
                RemainingDays = p.TrashedAt.HasValue
                    ? (int)Math.Max(0, Math.Ceiling(retentionPeriodDays - (now - p.TrashedAt.Value).TotalDays))
                    : retentionPeriodDays,
                CanRestore = p.TrashedAt.HasValue && (retentionPeriodDays - (now - p.TrashedAt.Value).TotalDays) > 0,
                TrashedAt = p.TrashedAt ?? default,
            })
            .ToPaginatedListAsync(request.PageNumberValue, request.PageSizeValue);

        foreach (var dto in paginatedResult.Items)
        {
            dto.CategoryName = localizer[$"Category.{dto.CategoryCode}.Name", dto.CategoryName];

            if (!string.IsNullOrEmpty(dto.MainImageUrl))
                dto.MainImageUrl = s3ImageService.GetImageUrls(dto.MainImageUrl).Small;
        }

        return Result.Success(paginatedResult);
    }
}
