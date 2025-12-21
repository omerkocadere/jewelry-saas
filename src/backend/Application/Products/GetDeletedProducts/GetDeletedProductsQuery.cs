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
}

internal sealed class GetDeletedProductsQueryHandler(
    IApplicationDbContext context,
    TimeProvider timeProvider,
    IS3ImageService s3ImageService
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
        var query = context
            .Products.Where(p => p.State == ProductState.Deleted)
            .Where(p => p.TrashedAt.HasValue && p.TrashedAt.Value > cutoffDate); // Only show restorable items

        // Filter by store if specified
        if (request.StoreId.HasValue)
        {
            query = query.Where(p => p.StoreId == request.StoreId);
        }

        var paginatedResult = await query
            .OrderByDescending(p => p.TrashedAt) // Most recent first
            .Include(p => p.Category)
            .Include(p => p.Store)
            .Include(p => p.Images)
            .WhereIf(request.StoreId, p => p.StoreId == request.StoreId!.Value)
            .WhereIf(request.SearchTerm, p => p.Code.Contains(request.SearchTerm!))
            .OrderBy(request.OrderBy ?? "Created desc")
            .Select(p => new DeletedProductDto
            {
                Id = p.Id,
                Code = p.Code,
                CategoryName = p.Category!.Name,
                // store the ImageKey for now; we'll convert to full URL after query
                MainImageUrl = p.Images.OrderBy(i => i.DisplayOrder).Select(i => i.ImageKey).FirstOrDefault(),
                StoreName = p.Store!.Name,
                RemainingDays = p.TrashedAt.HasValue ? Math.Max(0, 30 - (now - p.TrashedAt.Value).Days) : 30, // Failsafe: if TrashedAt is null, assume full 30 days
                CanRestore = p.TrashedAt.HasValue && Math.Max(0, 30 - (now - p.TrashedAt.Value).Days) > 0,
                TrashedAt = p.TrashedAt ?? default,
            })
            .ToPaginatedListAsync(request.PageNumberValue, request.PageSizeValue);

        // Enrich MainImageUrl to real S3 URLs (Small) using the image key returned above
        foreach (var dto in paginatedResult.Items.Where(dto => !string.IsNullOrEmpty(dto.MainImageUrl)))
        {
            dto.MainImageUrl = s3ImageService.GetImageUrls(dto.MainImageUrl!).Small;
        }

        return Result.Success(paginatedResult);
    }
}
