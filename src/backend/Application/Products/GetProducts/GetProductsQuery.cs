using System.Linq.Expressions;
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
    ICurrentUser currentUser,
    IExchangeRateService exchangeRateService,
    IS3ImageService s3ImageService,
    ILocalizer localizer,
    ILogger<GetProductsQueryHandler> logger
) : IQueryHandler<GetProductsQuery, PaginatedList<ProductSummaryDto>>
{
    public async Task<Result<PaginatedList<ProductSummaryDto>>> Handle(
        GetProductsQuery request,
        CancellationToken cancellationToken
    )
    {
        // Load tenant currency preference, then fetch gold + fiat (only the needed currency)
        var displayCurrency = await context.GetDisplayCurrencyAsync(currentUser.TenantId, cancellationToken);
        var (goldRate, currencyRate) = await exchangeRateService.GetRatesForDisplayAsync(
            displayCurrency,
            logger,
            cancellationToken
        );

        // Build query with filters
        // Note: TenantId filtering handled by global query filter (ApplicationDbContext)
        // SuperAdmin (currentUser.TenantId = null) sees all products automatically
        var filteredQuery = context
            .Products // Separate queries: 1 for Products, 1 for Images
            .ExcludeTrashed() // Centralized: Exclude Deleted products (see ProductQueryExtensions)
            .WhereIf(request.CategoryId, p => p.CategoryId == request.CategoryId!.Value)
            .WhereIf(request.State, p => p.State == request.State!.Value)
            .WhereIf(request.IsPublic, p => p.IsPublic == request.IsPublic!.Value)
            .WhereIf(request.StoreId, p => p.StoreId == request.StoreId!.Value)
            .WhereIf(request.TenantName, p => p.Tenant!.Name.StartsWith(request.TenantName!))
            .WhereIf(request.SearchTerm, p => p.Code.Contains(request.SearchTerm!));

        // Price (conceptually) is a calculated field:
        //   (WorkmanshipRate + FinenessCoefficient) * NetWeight * GoldRate * CurrencyRate * (1 + ProfitMargin / 100)
        // It is not stored in the database, so Dynamic LINQ cannot sort by "price" directly.
        // GoldRate and CurrencyRate are constant multipliers for all products in this query,
        // so for sorting we can omit them and use:
        //   (WorkmanshipRate + FinenessCoefficient) * NetWeight * (1 + ProfitMargin / 100m)
        // which yields the same relative ordering as the full formula above.
        // KaratFineness.GetFineness() cannot be translated to SQL, so we inline the karat lookup.
        // Switch expressions are not allowed in LINQ expression trees (CS8514), so we use ternary chains.
        var orderByClause = request.OrderBy ?? "Created desc";
        IQueryable<Product> query;
        if (orderByClause.Contains("price", StringComparison.OrdinalIgnoreCase))
        {
            var descending = orderByClause.Contains("desc", StringComparison.OrdinalIgnoreCase);
#pragma warning disable S3358 // EF LINQ expression trees don’t support switch; flat ternary required
            Expression<Func<Product, decimal>> priceKey = p =>
                (
                    p.WorkmanshipRate
                    + (
                        p.Purity == Karat.Karat8 ? KaratFineness.Karat8Fineness
                        : p.Purity == Karat.Karat10 ? KaratFineness.Karat10Fineness
                        : p.Purity == Karat.Karat14 ? KaratFineness.Karat14Fineness
                        : p.Purity == Karat.Karat18 ? KaratFineness.Karat18Fineness
                        : p.Purity == Karat.Karat22 ? KaratFineness.Karat22Fineness
                        : KaratFineness.Karat24Fineness
                    )
                )
                * p.NetWeight
                * (1 + p.ProfitMargin / 100m);
#pragma warning restore S3358
            query = descending ? filteredQuery.OrderByDescending(priceKey) : filteredQuery.OrderBy(priceKey);
        }
        else
        {
            query = filteredQuery.OrderBy(orderByClause);
        }

        var paginatedProducts = await query.ProjectToPagedAsync<ProductSummaryDto>(request);

        // Enrich DTOs with calculated prices and S3 thumbnail URLs (in-memory, no DB calls)
        foreach (var dto in paginatedProducts.Items)
        {
            (dto.Price, dto.CurrencyCode) = ProductEnrichment.CalculateDisplayPrice(
                dto.WorkmanshipRate,
                dto.Purity,
                dto.NetWeight,
                goldRate,
                dto.ProfitMargin,
                displayCurrency,
                currencyRate
            );
            dto.CategoryName = localizer[$"Category.{dto.CategoryCode}.Name", dto.CategoryName];

            if (dto.MainImageKey is { Length: > 0 })
            {
                var urls = s3ImageService.GetImageUrls(dto.MainImageKey);
                dto.MainImage = new() { SmallUrl = urls.Small, MediumUrl = urls.Medium };
            }
        }

        return Result.Success(paginatedProducts);
    }
}
