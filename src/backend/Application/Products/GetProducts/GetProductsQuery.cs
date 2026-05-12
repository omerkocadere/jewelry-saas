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
    /// <summary>Filters by product code (partial match against <c>Product.Code</c>).</summary>
    public string? ProductCode { get; init; }
    public int? CategoryId { get; init; }
    public ProductState? State { get; init; }
    public bool? IsPublic { get; init; }
    public int? StoreId { get; init; }
    public int? TenantId { get; init; }
    public PricingMode? PricingMode { get; init; }
    public MetalType? MetalType { get; init; }

    /// <summary>Filter to products sold by any of these users (matches <c>Product.SoldByUserId</c>). Translates to SQL IN (...).</summary>
    public int[]? SoldByUserIds { get; init; }

    /// <summary>Inclusive lower bound for the sale timestamp (UTC).</summary>
    public DateTimeOffset? SoldAfter { get; init; }

    /// <summary>
    /// Inclusive upper-bound date (date-only semantics). Products sold on or before this date
    /// are included. The value is expected to represent midnight UTC (e.g. <c>2025-03-15T00:00:00Z</c>);
    /// the filter translates this to <c>SoldAt &lt; SoldBefore + 1 day</c> to cover the full calendar day.
    /// </summary>
    public DateTimeOffset? SoldBefore { get; init; }

    /// <summary>
    /// Inclusive lower bound for the sale price, normalized to the tenant's preferred display currency.
    /// Cross-currency products are converted using current exchange rates before comparison.
    /// </summary>
    public decimal? SoldPriceMin { get; init; }

    /// <summary>
    /// Inclusive upper bound for the sale price, normalized to the tenant's preferred display currency.
    /// Cross-currency products are converted using current exchange rates before comparison.
    /// </summary>
    public decimal? SoldPriceMax { get; init; }
}

internal sealed class GetProductsQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IExchangeRateService exchangeRateService,
    ICloudFrontSigningService cfSigningService,
    ILocalizer localizer
) : IQueryHandler<GetProductsQuery, PaginatedList<ProductSummaryDto>>
{
    public async Task<Result<PaginatedList<ProductSummaryDto>>> Handle(
        GetProductsQuery request,
        CancellationToken cancellationToken
    )
    {
        // Fetch all rates at once — used for both price sorting and per-item enrichment.
        // Metal rates are already in the display currency (e.g. XAU_USD when display=USD).
        // Conversion rates are multipliers: sourcePrice × factor = displayPrice.
        // PreferredCurrency is read fresh from the DB so currency changes take effect immediately.
        var displayCurrency = currentUser.TenantId.HasValue
            ? await context
                .TenantSettings.AsNoTracking()
                .Where(s => s.TenantId == currentUser.TenantId.Value)
                .Select(s => s.PreferredCurrency)
                .SingleAsync(cancellationToken)
            : DisplayCurrency.TRY;

        var metalRates = await exchangeRateService.GetMetalRatesAsync(displayCurrency, cancellationToken);
        var conversionRates = await exchangeRateService.GetConversionRatesAsync(displayCurrency, cancellationToken);

        var goldRate = metalRates.Gold?.Price;
        var silverRate = metalRates.Silver?.Price;

        // Conversion multipliers: sourcePrice × factor = price in displayCurrency.
        // Same-currency entry is always 1.0 (GetConversionRatesAsync guarantees it, never null).
        // Cross-currency entries are null when the provider feed is unavailable.
        var tryRate = conversionRates.GetValueOrDefault(DisplayCurrency.TRY);
        var usdRate = conversionRates.GetValueOrDefault(DisplayCurrency.USD);
        var eurRate = conversionRates.GetValueOrDefault(DisplayCurrency.EUR);
        var conversionRatesAvailable = tryRate.HasValue && usdRate.HasValue && eurRate.HasValue;

        if ((request.SoldPriceMin.HasValue || request.SoldPriceMax.HasValue) && !conversionRatesAvailable)
            return Result.Failure<PaginatedList<ProductSummaryDto>>(ExchangeRateErrors.ConversionRatesUnavailable);

        // Non-nullable for EF LINQ expression trees. GetValueOrDefault() is 0 when null,
        // but WhereIf only applies when filter is active — at which point rates are non-null (guarded above).
        var tryRateVal = tryRate.GetValueOrDefault();
        var usdRateVal = usdRate.GetValueOrDefault();
        var eurRateVal = eurRate.GetValueOrDefault();

        // Note: TenantId filtering handled by global query filter (ApplicationDbContext)
        // SuperAdmin (currentUser.TenantId = null) sees all products automatically
        var filteredQuery = context
            .Products.ExcludeTrashed()
            .WhereIf(request.CategoryId, p => p.CategoryId == request.CategoryId!.Value)
            .WhereIf(request.State, p => p.State == request.State!.Value)
            .WhereIf(request.IsPublic, p => p.IsPublic == request.IsPublic!.Value)
            .WhereIf(request.StoreId, p => p.StoreId == request.StoreId!.Value)
            .WhereIf(request.TenantId, p => p.TenantId == request.TenantId!.Value)
            .WhereIf(request.ProductCode, p => p.Code.Contains(request.ProductCode!))
            .WhereIf(request.PricingMode, p => p.PricingMode == request.PricingMode!.Value)
            .WhereIf(
                request.MetalType,
                p => p.PricingMode == PricingMode.GramBased && p.MetalType == request.MetalType!.Value
            )
            .WhereIf(
                request.SoldByUserIds is { Length: > 0 },
                p => p.SoldByUserId != null && request.SoldByUserIds!.Contains(p.SoldByUserId!.Value)
            )
            .WhereIf(request.SoldAfter, p => p.SoldAt >= request.SoldAfter!.Value)
            .WhereIf(request.SoldBefore, p => p.SoldAt < request.SoldBefore!.Value.AddDays(1))
#pragma warning disable S3358 // EF LINQ expression trees require flat ternary chains
            .WhereIf(
                request.SoldPriceMin,
                p =>
                    (
                        p.SoldCurrencyCode == DisplayCurrency.USD ? p.SoldPrice * usdRateVal
                        : p.SoldCurrencyCode == DisplayCurrency.EUR ? p.SoldPrice * eurRateVal
                        : p.SoldPrice * tryRateVal
                    ) >= request.SoldPriceMin!.Value
            )
            .WhereIf(
                request.SoldPriceMax,
                p =>
                    (
                        p.SoldCurrencyCode == DisplayCurrency.USD ? p.SoldPrice * usdRateVal
                        : p.SoldCurrencyCode == DisplayCurrency.EUR ? p.SoldPrice * eurRateVal
                        : p.SoldPrice * tryRateVal
                    ) <= request.SoldPriceMax!.Value
            );
#pragma warning restore S3358

        var orderByClause = request.OrderBy ?? "Created desc";
        // Translate DTO-level field names that don't map directly to entity properties.
        // Dynamic LINQ supports dot notation for navigation properties; EF Core translates them to JOINs in SQL.
        orderByClause = orderByClause.Replace("categoryName", "Category.Name", StringComparison.OrdinalIgnoreCase);
        orderByClause = orderByClause.Replace("tenantName", "Tenant.Name", StringComparison.OrdinalIgnoreCase);

        IQueryable<Product> query;
        var isPriceSort = orderByClause.ToLowerInvariant() is "price" or "price asc" or "price desc";
        if (isPriceSort)
        {
            var descending = orderByClause.Equals("price desc", StringComparison.OrdinalIgnoreCase);

            if (!goldRate.HasValue)
                return Result.Failure<PaginatedList<ProductSummaryDto>>(ExchangeRateErrors.GoldRateUnavailable);

            if (!silverRate.HasValue)
                return Result.Failure<PaginatedList<ProductSummaryDto>>(ExchangeRateErrors.SilverRateUnavailable);

            if (!conversionRatesAvailable)
                return Result.Failure<PaginatedList<ProductSummaryDto>>(ExchangeRateErrors.ConversionRatesUnavailable);

            var goldParam = goldRate.Value;
            var silverParam = silverRate.Value;
            var tryParam = tryRateVal;
            var usdParam = usdRateVal;
            var eurParam = eurRateVal;

            // IMPORTANT: goldParam/silverParam SQL types are inferred by EF Core 10 from the Workmanship column
            // precision (currently decimal(8,3) in ProductConfiguration → max 99,999). Do not tighten
            // Workmanship precision below decimal(8,3) without also re-evaluating this expression.
            // All values are in display currency — sort order matches displayed prices.
#pragma warning disable S3358 // EF LINQ expression trees require flat ternary chains
            Expression<Func<Product, decimal?>> priceExpr = p =>
                p.PricingMode == PricingMode.GramBased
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
                    : p.FixedCost
                        * (
                            p.FixedCostCurrency == DisplayCurrency.USD ? usdParam
                            : p.FixedCostCurrency == DisplayCurrency.EUR ? eurParam
                            : tryParam
                        )
                        * (1 + p.ProfitMargin / 100m);
#pragma warning restore S3358

            query = descending ? filteredQuery.OrderByDescending(priceExpr) : filteredQuery.OrderBy(priceExpr);
        }
        else
        {
            query = filteredQuery.OrderBy(orderByClause);
        }

        var paginatedProducts = await query.ProjectToPagedAsync<ProductSummaryDto>(request);

        // Build context once — reused for every item in the loop.
        var priceCtx = new PriceCalculationContext(metalRates, displayCurrency, conversionRates);

        foreach (var dto in paginatedProducts.Items)
        {
            (dto.Price, dto.CurrencyCode) = ProductEnrichment.CalculatePrice(dto, dto.ProfitMargin, priceCtx);
            ProductEnrichment.EnrichCategoryName(dto, localizer);

            if (dto.MainImageKey is { Length: > 0 })
            {
                var urls = cfSigningService.GetSignedImageUrls(dto.MainImageKey);
                dto.MainImage = new() { SmallUrl = urls.Small, MediumUrl = urls.Medium };
            }
        }

        return Result.Success(paginatedProducts);
    }
}
