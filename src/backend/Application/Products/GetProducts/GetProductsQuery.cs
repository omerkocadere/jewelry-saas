using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.GetProducts;

public sealed record GetProductsQuery : QueryParamsBase, IQuery<PaginatedList<ProductSummaryDto>>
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
) : IQueryHandler<GetProductsQuery, PaginatedList<ProductSummaryDto>>
{
    public async Task<Result<PaginatedList<ProductSummaryDto>>> Handle(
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
            .Products // Separate queries: 1 for Products, 1 for Images
            .ExcludeTrashed() // Centralized: Exclude Deleted products (see ProductQueryExtensions)
            .WhereIf(request.CategoryId, p => p.CategoryId == request.CategoryId!.Value)
            .WhereIf(request.State, p => p.State == request.State!.Value)
            .WhereIf(request.IsPublic, p => p.IsPublic == request.IsPublic!.Value)
            .WhereIf(request.StoreId, p => p.StoreId == request.StoreId!.Value)
            .WhereIf(request.TenantName, p => p.Tenant!.Name.StartsWith(request.TenantName!))
            .WhereIf(request.SearchTerm, p => p.Code.Contains(request.SearchTerm!))
            .OrderBy(request.OrderBy ?? "Created desc");

        var paginatedProducts = await query.ProjectToPagedAsync<ProductSummaryDto>(request);

        // Enrich DTOs with calculated fields and S3 URLs (in-memory, no DB calls)

        foreach (var dto in paginatedProducts.Items)
        {
            // Price = Cost * WeightInGrams * GoldPrice * (1 + ProfitMargin/100)
            dto.Price = exchangeRate.HasValue
                ? dto.Cost * dto.WeightInGrams * exchangeRate.Value * (1 + dto.ProfitMargin / 100)
                : 0;

            // MainImageUrl is already set by Mapster mapping from Product.Images[0].ImageKey
            // Just need to convert ImageKey to S3 URL if exists
            if (!string.IsNullOrEmpty(dto.MainImageKey))
            {
                dto.MainImageUrl = s3ImageService.GetImageUrls(dto.MainImageKey).Small;
            }
        }

        return Result.Success(paginatedProducts);
    }
}
