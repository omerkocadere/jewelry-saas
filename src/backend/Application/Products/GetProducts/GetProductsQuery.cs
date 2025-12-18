using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.GetProducts;

/// <summary>
/// Query to retrieve paginated list of products with filtering options.
/// </summary>
/// <remarks>
/// <para>
/// <b>Filtering Options:</b>
///
/// <list type="bullet">
///   <item><description>CategoryId - Filter by category</description></item>
///   <item><description>State - Filter by ProductState (Draft, Active, Archived)</description></item>
///   <item><description>IsPublic - Filter by public visibility</description></item>
///   <item><description>SearchTerm - Search in Code, Purity, Description fields</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Pagination and Sorting:</b>
/// - Uses QueryParamsBase (PageNumber, PageSize, OrderBy, SearchTerm)
/// - Default sorting: Created DESC (newest first)
/// - Supports dynamic sorting via OrderBy parameter
/// </para>
///
/// <para>
/// <b>Image Optimization:</b>
/// - Returns thumbnail URLs only (small size: 100x100px) for performance
/// - Uses IS3ImageService.GetImageUrls() for direct S3 URLs
/// - Full images available via GetProductByIdQuery
/// </para>
///
/// <para>
/// <b>Tenant Isolation:</b>
/// - Automatically filters by ICurrentUser.TenantId (global query filter in ApplicationDbContext)
/// - SuperAdmin (TenantId = null) sees all products automatically - filter bypassed
/// </para>
///
/// <para>
/// <b>Price Calculation:</b>
/// - Price = UnitPrice * ExchangeRate
/// - UnitPrice already includes profit margin (calculated during product creation)
/// </para>
/// </remarks>
public sealed record GetProductsQuery : QueryParamsBase, IQuery<PaginatedList<ProductDto>>
{
    public int? CategoryId { get; init; }
    public ProductState? State { get; init; }
    public bool? IsPublic { get; init; }
    public int? StoreId { get; init; }
}

internal sealed class GetProductsQueryHandler(
    IApplicationDbContext context,
    IExchangeRateService exchangeRateService,
    IS3ImageService s3ImageService
) : IQueryHandler<GetProductsQuery, PaginatedList<ProductDto>>
{
    public async Task<Result<PaginatedList<ProductDto>>> Handle(
        GetProductsQuery request,
        CancellationToken cancellationToken
    )
    {
        // Get current gold exchange rate
        var rateResult = await exchangeRateService.GetCurrentGoldRateAsync();
        if (rateResult.IsFailure)
        {
            return Result.Failure<PaginatedList<ProductDto>>(rateResult.Error);
        }

        var exchangeRate = rateResult.Value;

        // Build query with filters
        // Note: TenantId filtering handled by global query filter (ApplicationDbContext)
        // SuperAdmin (currentUser.TenantId = null) sees all products automatically
        var query = context
            .Products.AsSplitQuery() // Use Split Query to avoid Cartesian Explosion warning
            .WhereIf(request.CategoryId, p => p.CategoryId == request.CategoryId!.Value)
            .WhereIf(request.State, p => p.State == request.State!.Value)
            .WhereIf(request.IsPublic, p => p.IsPublic == request.IsPublic!.Value)
            .WhereIf(request.StoreId, p => p.StoreId == request.StoreId!.Value)
            .WhereIf(
                request.SearchTerm,
                p =>
                    p.Code.Contains(request.SearchTerm!)
                    || (p.Description != null && p.Description.Contains(request.SearchTerm!))
            )
            .OrderBy(request.OrderBy ?? "Created desc");

        // Use ProjectToPagedAsync for clean pagination with Mapster mapping
        var paginatedProducts = await query.ProjectToPagedAsync<ProductDto>(request);

        // Enrich DTOs with calculated fields and S3 URLs
        foreach (var dto in paginatedProducts.Items)
        {
            dto.ExchangeRate = exchangeRate;
            dto.Price = dto.SellingWeight * exchangeRate;

            // Convert S3 ImageKeys to full URLs
            if (dto.Images != null && dto.Images.Count > 0)
            {
                // Find main image from the list
                var mainImage = dto.Images.FirstOrDefault(i => i.IsMainImage);
                if (mainImage != null)
                {
                    dto.MainImageUrl = s3ImageService.GetImageUrls(mainImage.ImageKey).Small;
                }
            }

            // Populate full Image objects if they exist (fix for empty URLs in Images array)
            if (dto.Images != null)
            {
                foreach (var img in dto.Images)
                {
                    var urls = s3ImageService.GetImageUrls(img.ImageKey);
                    img.SmallUrl = urls.Small;
                    img.MediumUrl = urls.Medium;
                    // Large and Original are not needed for list view, kept null to reduce payload
                }
            }
        }

        return Result.Success(paginatedProducts);
    }
}
