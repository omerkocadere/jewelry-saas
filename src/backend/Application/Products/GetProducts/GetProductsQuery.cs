using System.Linq.Expressions;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.GetProducts;

/// <summary>
/// Returns a paginated, filtered list of products for the current tenant.
/// SuperAdmins see all tenants; regular users are scoped by the global tenant filter.
/// </summary>
/// <remarks>
/// Price-based sorting (<c>OrderBy = "price"</c>) evaluates the full pricing formula in SQL
/// to keep pagination correct. All other sorts are handled by <see cref="QueryParamsBase"/>.
/// </remarks>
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
    ILocalizer localizer
) : IQueryHandler<GetProductsQuery, PaginatedList<ProductSummaryDto>>
{
    public async Task<Result<PaginatedList<ProductSummaryDto>>> Handle(
        GetProductsQuery request,
        CancellationToken cancellationToken
    )
    {
        // Fetch all rates at once — used for both price sorting and per-item enrichment.
        // PreferredCurrency is read fresh from the DB so currency changes take effect immediately.
        var displayCurrency = currentUser.TenantId.HasValue
            ? await context
                .Tenants.AsNoTracking()
                .Where(t => t.Id == currentUser.TenantId.Value)
                .Select(t => t.PreferredCurrency)
                .FirstOrDefaultAsync(cancellationToken)
            : DisplayCurrency.TRY;

        var rates = await exchangeRateService.GetDisplayRatesAsync(displayCurrency, cancellationToken);

        // TRY is included so FixedCost products denominated in TRY get a 1.0 rate from the dictionary
        // without a DB call. Without it, fiatTryRates.GetValueOrDefault(TRY) would be 0m and corrupt their price.
        var fiatTryRates = await exchangeRateService.GetFiatTryRatesAsync(
            [DisplayCurrency.TRY, DisplayCurrency.USD, DisplayCurrency.EUR],
            cancellationToken
        );

        var goldRate = rates.MetalRates.GetValueOrDefault(MetalType.Gold);
        var silverRate = rates.MetalRates.GetValueOrDefault(MetalType.Silver);
        var displayCurrencyRate = rates.DisplayCurrencyRate;

        // Note: TenantId filtering handled by global query filter (ApplicationDbContext)
        // SuperAdmin (currentUser.TenantId = null) sees all products automatically
        var filteredQuery = context
            .Products.ExcludeTrashed()
            .WhereIf(request.CategoryId, p => p.CategoryId == request.CategoryId!.Value)
            .WhereIf(request.State, p => p.State == request.State!.Value)
            .WhereIf(request.IsPublic, p => p.IsPublic == request.IsPublic!.Value)
            .WhereIf(request.StoreId, p => p.StoreId == request.StoreId!.Value)
            .WhereIf(request.TenantName, p => p.Tenant!.Name.StartsWith(request.TenantName!))
            .WhereIf(request.SearchTerm, p => p.Code.Contains(request.SearchTerm!));

        var orderByClause = request.OrderBy ?? "Created desc";
        // Translate DTO-level field names that don't map directly to entity properties.
        // Dynamic LINQ supports dot notation for navigation properties; EF Core translates them to JOINs in SQL.
        orderByClause = orderByClause.Replace("categoryName", "Category.Name", StringComparison.OrdinalIgnoreCase);

        IQueryable<Product> query;
        var isPriceSort = orderByClause.ToLowerInvariant() is "price" or "price asc" or "price desc";
        if (isPriceSort)
        {
            var descending = orderByClause.Equals("price desc", StringComparison.OrdinalIgnoreCase);

            if (!goldRate.HasValue)
                return Result.Failure<PaginatedList<ProductSummaryDto>>(ExchangeRateErrors.GoldRateUnavailable);

            var goldParam = goldRate.Value;
            var silverParam = silverRate ?? 0m;
            var usdParam = fiatTryRates.GetValueOrDefault(DisplayCurrency.USD) ?? 0m;
            var eurParam = fiatTryRates.GetValueOrDefault(DisplayCurrency.EUR) ?? 0m;

            // IMPORTANT: goldParam/silverParam SQL types are inferred by EF Core 10 from the Workmanship column
            // precision (currently decimal(8,3) in ProductConfiguration → max 99,999). Do not tighten
            // Workmanship precision below decimal(8,3) without also re-evaluating this expression.
#pragma warning disable S3358 // EF LINQ expression trees require flat ternary chains
            Expression<Func<Product, decimal?>> priceExpr = p =>
                p.PricingMode == PricingMode.MetalRate
                    ? (
                        p.Workmanship
                        + (
                            p.Purity == Karat.Karat8 ? KaratFineness.Karat8Fineness
                            : p.Purity == Karat.Karat10 ? KaratFineness.Karat10Fineness
                            : p.Purity == Karat.Karat14 ? KaratFineness.Karat14Fineness
                            : p.Purity == Karat.Karat18 ? KaratFineness.Karat18Fineness
                            : p.Purity == Karat.Karat22 ? KaratFineness.Karat22Fineness
                            : p.Purity == Karat.Karat24 ? KaratFineness.Karat24Fineness
                            : p.Purity == Karat.Silver800 ? KaratFineness.Silver800Fineness
                            : p.Purity == Karat.Silver835 ? KaratFineness.Silver835Fineness
                            : p.Purity == Karat.Silver925 ? KaratFineness.Silver925Fineness
                            : KaratFineness.Silver999Fineness
                        )
                    )
                        * p.NetWeight
                        * (p.MetalType == MetalType.Gold ? goldParam : silverParam)
                        * (1 + p.ProfitMargin / 100m)
                : p.FixedCostCurrency == DisplayCurrency.USD ? p.FixedCost * usdParam * (1 + p.ProfitMargin / 100m)
                : p.FixedCostCurrency == DisplayCurrency.EUR ? p.FixedCost * eurParam * (1 + p.ProfitMargin / 100m)
                : p.FixedCost * (1 + p.ProfitMargin / 100m);
#pragma warning restore S3358

            query = descending ? filteredQuery.OrderByDescending(priceExpr) : filteredQuery.OrderBy(priceExpr);
        }
        else
        {
            query = filteredQuery.OrderBy(orderByClause);
        }

        var paginatedProducts = await query.ProjectToPagedAsync<ProductSummaryDto>(request);

        // Build context once — reused for every item in the loop.
        // fiatTryRates (USD/EUR/TRY) were fetched above and are shared between price sort and enrichment.
        var priceCtx = new PriceCalculationContext(
            goldRate,
            silverRate,
            displayCurrencyRate,
            displayCurrency,
            fiatTryRates
        );

        foreach (var dto in paginatedProducts.Items)
        {
            (dto.Price, dto.CurrencyCode) = ProductEnrichment.CalculatePrice(
                dto.PricingMode,
                dto.MetalType,
                dto.Workmanship,
                dto.Purity,
                dto.NetWeight,
                dto.ProfitMargin,
                dto.FixedCostInfo,
                priceCtx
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
