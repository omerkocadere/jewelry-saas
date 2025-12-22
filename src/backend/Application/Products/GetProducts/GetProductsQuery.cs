using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.GetProducts;

public sealed record GetProductsQuery : QueryParamsBase, IQuery<PaginatedList<ProductDto>>
{
    public int? CategoryId { get; init; }
    public ProductState? State { get; init; }
    public bool? IsPublic { get; init; }
    public int? StoreId { get; init; }
    public string? TenantName { get; init; }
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
        var exchangeRate = rateResult.IsSuccess ? rateResult.Value : (decimal?)null;

        // Build query with filters
        // Note: TenantId filtering handled by global query filter (ApplicationDbContext)
        // SuperAdmin (currentUser.TenantId = null) sees all products automatically
        var query = context
            .Products.AsSplitQuery() // Use Split Query to avoid Cartesian Explosion warning
            .Where(p => p.State != ProductState.Deleted) // Exclude Deleted products
            .WhereIf(request.CategoryId, p => p.CategoryId == request.CategoryId!.Value)
            .WhereIf(request.State, p => p.State == request.State!.Value)
            .WhereIf(request.IsPublic, p => p.IsPublic == request.IsPublic!.Value)
            .WhereIf(request.StoreId, p => p.StoreId == request.StoreId!.Value)
            .WhereIf(request.TenantName, p => p.Tenant != null && p.Tenant.Name == request.TenantName) // SuperAdmin search (Name is unique + indexed)
            .WhereIf(request.SearchTerm, p => p.Code.Contains(request.SearchTerm!))
            .OrderBy(request.OrderBy ?? "Created desc");

        // Use ProjectToPagedAsync for clean pagination with Mapster mapping
        var paginatedProducts = await query.ProjectToPagedAsync<ProductDto>(request);

        // Enrich DTOs with calculated fields and S3 URLs
        foreach (var dto in paginatedProducts.Items)
        {
            if (exchangeRate.HasValue)
            {
                dto.ExchangeRate = exchangeRate.Value;
                dto.Price = dto.SellingWeight * exchangeRate.Value;
            }
            else
            {
                dto.ExchangeRate = 0;
                dto.Price = 0;
            }

            // Convert S3 ImageKeys to full URLs
            if (dto.Images != null && dto.Images.Count > 0)
            {
                // Find main image from the list
                var mainImage = dto.Images.FirstOrDefault(i => i.DisplayOrder == 1);
                if (mainImage != null)
                {
                    dto.MainImageUrl = s3ImageService.GetImageUrls(mainImage.ImageKey).Small;
                }

                // Populate full Image objects if they exist (fix for empty URLs in Images array)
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
