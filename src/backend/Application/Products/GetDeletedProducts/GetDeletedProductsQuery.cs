using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Products.Common;

namespace KuyumSmart.Application.Products.GetDeletedProducts;

/// <summary>
/// Query to retrieve products in trash (Deleted state) for restoration or permanent deletion.
/// </summary>
/// <remarks>
/// <para>Returns products where:
/// - State = Deleted
/// - IsDeleted = false (not permanently deleted yet)
/// - Can be restored within 30-day retention period
/// - Includes remaining days until auto-deletion</para>
///
/// <para><b>Whose bin.</b> A shop's own through the tenant filter; every shop's for the platform, narrowable to
/// one by <see cref="TenantId"/>.</para>
/// </remarks>
public sealed record GetDeletedProductsQuery
    : QueryParamsBase,
        IQuery<PaginatedList<DeletedProductDto>>,
        IProductAuditFilter,
        ITenantScoped,
        IOpenToSuperAdmin
{
    /// <summary>What the list may be sorted by — see <see cref="QueryParamsBase.SortableBy"/>.</summary>
    internal static readonly SortColumns Sorts = SortColumns.Of("code", "created", "lastModified", "trashedAt");

    public override SortColumns SortableBy(ICurrentUser caller) => Sorts;

    public string? ProductCode { get; init; }
    public int? StoreId { get; init; }
    public int? TenantId { get; init; }
    public DateTimeOffset? CreatedAfter { get; init; }
    public DateTimeOffset? CreatedBefore { get; init; }
    public int[]? CreatedByUserIds { get; init; }
    public DateTimeOffset? LastModifiedAfter { get; init; }
    public DateTimeOffset? LastModifiedBefore { get; init; }
    public int[]? LastModifiedByUserIds { get; init; }
}

internal sealed class GetDeletedProductsQueryHandler(
    IApplicationDbContext context,
    TimeProvider timeProvider,
    ICloudFrontSigningService cfSigningService,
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
        var paginatedResult = await (context.DataScope.IsPlatform ? context.Products.AcrossShops() : context.Products)
            .Include(p => p.Category)
            .Include(p => p.Store)
            .Include(p => p.Images)
            .OnlyTrashed()
            .Where(p => p.TrashedAt.HasValue && p.TrashedAt.Value > cutoffDate)
            .WhereIf(request.ProductCode, p => p.Code.Contains(request.ProductCode!))
            .ApplyAuditFilters(request)
            // The piece deleted last leads: what someone opens the bin for is what was just thrown away.
            .OrderBy(request.OrderBy ?? "trashedAt desc", GetDeletedProductsQuery.Sorts)
            .Select(p => new DeletedProductDto
            {
                Id = p.Id,
                Code = p.Code,
                CategoryCode = p.Category!.Code,
                CategoryName = p.Category.Name,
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
                ShortCode = p.ShortCode,
                Created = p.Created,
                CreatedBy = p.CreatedBy,
                LastModified = p.LastModified,
                LastModifiedBy = p.LastModifiedBy,
            })
            .PageByAsync(request, cancellationToken);

        var userNames = await context.Users.ResolveAsync(
            paginatedResult.Items.SelectMany(p => new[] { p.CreatedBy, p.LastModifiedBy }),
            cancellationToken
        );

        userNames.Enrich(paginatedResult.Items);

        foreach (var dto in paginatedResult.Items)
        {
            dto.CategoryName = localizer[$"Category.{dto.CategoryCode}.Name", dto.CategoryName];

            if (!string.IsNullOrEmpty(dto.MainImageUrl))
                dto.MainImageUrl = cfSigningService.GetSignedImageUrls(dto.MainImageUrl).Small;
        }

        return Result.Success(paginatedResult);
    }
}
