using System.Linq.Expressions;
using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Confidentiality;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.GetProducts;

/// <summary>
/// Returns a paginated, filtered list of products for the current tenant.
/// The platform reads every shop's, narrowable to one by <see cref="TenantId"/>; a shop reads its own through
/// the tenant filter.
/// </summary>
/// <remarks>
/// Price-based sorting (<c>OrderBy = "price"</c>) evaluates the full pricing formula in SQL
/// to keep pagination correct. Every other sort is a column of <see cref="GetProductsQuery.SortableBy"/>.
/// </remarks>
public sealed record GetProductsQuery
    : QueryParamsBase,
        IQuery<PaginatedList<ProductSummaryDto>>,
        IProductFilter,
        ITenantScoped,
        IOpenToSuperAdmin
{
    /// <summary>
    /// What anyone may sort the list by — see <see cref="SortableBy"/>. The price is an expression, not a
    /// column: the handler sorts it itself, alone.
    /// </summary>
    internal static readonly SortColumns Sorts = SortColumns.Of(
        "productName",
        "code",
        ("categoryName", "Category.Name"),
        "purity",
        "grossWeight",
        "netWeight",
        "measurementValue",
        "state",
        "isPublic",
        "soldAt",
        "soldPrice",
        ("tenantName", "Tenant.Name"),
        "created",
        "lastModified",
        new SortColumn(ByPrice, ByPrice, Computed: true)
    );

    /// <summary>
    /// And the margin, for a caller who reads the cost (<c>ICurrentUser.CanSeeProductCost</c>). The margin, the
    /// workmanship and the cost are one fact, and the payload withholds all three from everyone else
    /// (<c>ProductConfidentiality</c>): an order by any of them would rank the pieces by it.
    /// </summary>
    internal static readonly SortColumns SortsWithCost = Sorts.And("profitMargin");

    /// <summary>The price sort, each way, as <see cref="SortColumns.Translate"/> gives it back.</summary>
    internal const string ByPrice = "price";

    internal const string ByPriceDescending = ByPrice + " desc";

    public override SortColumns SortableBy(ICurrentUser caller) => caller.CanSeeProductCost ? SortsWithCost : Sorts;

    /// <summary>Filters by product code (partial match against <c>Product.Code</c>).</summary>
    public string? ProductCode { get; init; }

    /// <summary>Filters by product name (partial match against <c>Product.ProductName</c>).</summary>
    public string? ProductName { get; init; }
    public int? CategoryId { get; init; }
    public ProductState? State { get; init; }
    public bool? IsPublic { get; init; }
    public int? StoreId { get; init; }
    public int? TenantId { get; init; }
    public PricingMode? PricingMode { get; init; }
    public MetalType? MetalType { get; init; }
    public Karat? Purity { get; init; }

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

    /// <summary>Filter products by exact measurement value (e.g. ring size 17).</summary>
    public decimal? MeasurementValue { get; init; }

    public DateTimeOffset? CreatedAfter { get; init; }
    public DateTimeOffset? CreatedBefore { get; init; }
    public int[]? CreatedByUserIds { get; init; }
    public DateTimeOffset? LastModifiedAfter { get; init; }
    public DateTimeOffset? LastModifiedBefore { get; init; }
    public int[]? LastModifiedByUserIds { get; init; }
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
        // Metal rates are already in the display currency (e.g. HAS_USD when display=USD).
        // Conversion rates are multipliers: sourcePrice × factor = displayPrice.
        var displayCurrency = await context.GetPreferredCurrencyAsync(currentUser, cancellationToken);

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

        // A shop's own pieces through the tenant filter; every shop's for the platform, narrowed by the filter's
        // TenantId when it names one. A shop that names another reads nothing: the filter and the name are ANDed.
        var filteredQuery = (context.DataScope.IsPlatform ? context.Products.AcrossShops() : context.Products)
            .ExcludeTrashed()
            .ApplyProductFilters(request, tryRateVal, usdRateVal, eurRateVal);

        // An order this caller is not offered never gets here: SortValidationBehaviour refused it.
        var columns = request.SortableBy(currentUser);
        var orderBy = request.OrderBy ?? "created desc";
        var sort = columns.Translate(orderBy);

        IQueryable<Product> query;
        if (sort is GetProductsQuery.ByPrice or GetProductsQuery.ByPriceDescending)
        {
            if (!goldRate.HasValue)
                return Result.Failure<PaginatedList<ProductSummaryDto>>(ExchangeRateErrors.GoldRateUnavailable);

            if (!silverRate.HasValue)
                return Result.Failure<PaginatedList<ProductSummaryDto>>(ExchangeRateErrors.SilverRateUnavailable);

            if (!conversionRatesAvailable)
                return Result.Failure<PaginatedList<ProductSummaryDto>>(ExchangeRateErrors.ConversionRatesUnavailable);

            var priceExpr = PriceSortExpression(goldRate.Value, silverRate.Value, tryRateVal, usdRateVal, eurRateVal);

            query = SortedByPrice(filteredQuery, priceExpr, descending: sort is GetProductsQuery.ByPriceDescending);
        }
        else
        {
            query = filteredQuery.OrderBy(orderBy, columns);
        }

        var paginatedProducts = await query.ProjectToPagedAsync<ProductSummaryDto>(request, cancellationToken);

        // SoldByUserId rides along so the seller snapshot can be marked too — one query for all three.
        var userNames = await context.Users.ResolveAsync(
            paginatedProducts.Items.SelectMany(p => new[] { p.CreatedBy, p.LastModifiedBy, p.SoldByUserId }),
            cancellationToken
        );

        // Build context once — reused for every item in the loop.
        var priceCtx = new PriceCalculationContext(metalRates, displayCurrency, conversionRates);

        // Fills the seller flag too — ProductBaseDto declares ISellerUserName. The name itself stays
        // the sale-time snapshot on the product.
        userNames.Enrich(paginatedProducts.Items);

        // ProfitMargin used to stay visible to store staff, on the reasoning that they negotiate with
        // it. That was a considered decision and it is deliberately reversed: the margin, the
        // workmanship and the cost are one fact wearing three faces, and leaving any of them redacts
        // none of them. What a seller negotiates with now is the shop's own latitude, which says how
        // far they may go without saying what the shop makes.
        var showsCost = currentUser.CanSeeProductCost;

        foreach (var dto in paginatedProducts.Items)
        {
            (dto.Price, dto.CurrencyCode) = ProductEnrichment.CalculatePrice(dto, dto.ProfitMargin ?? 0, priceCtx);
            ProductEnrichment.EnrichFineCost(dto, dto.ProfitMargin ?? 0);
            ProductEnrichment.EnrichCategoryName(dto, localizer);
            ProductConfidentiality.Redact(dto, showsCost);

            if (dto.MainImageKey is { Length: > 0 })
            {
                // Three display tiers for the list: Small for table-row thumbnails, Medium for grid cards,
                // and Large for the click-to-zoom preview (both the table row and the grid card open the
                // full-size image). Source is omitted to keep the payload lean.
                var urls = cfSigningService.GetSignedImageUrls(dto.MainImageKey);
                dto.MainImage = new()
                {
                    SmallUrl = urls.Small,
                    MediumUrl = urls.Medium,
                    LargeUrl = urls.Large,
                };
            }
        }

        return Result.Success(paginatedProducts);
    }

    /// <summary>The list by price, cheapest or dearest first, as a total order.</summary>
    /// <remarks>
    /// The price is computed, and pieces of one weight and one workmanship compute the same price: the id ends
    /// the sort here as <c>QueryableExtensions.OrderBy</c> ends every string sort, and in the same direction, so
    /// a page boundary cannot hand one of them out twice. <c>internal</c> so the emitted ORDER BY can be read.
    /// </remarks>
    internal static IQueryable<Product> SortedByPrice(
        IQueryable<Product> products,
        Expression<Func<Product, decimal?>> price,
        bool descending
    ) =>
        descending
            ? products.OrderByDescending(price).ThenByDescending(p => p.Id)
            : products.OrderBy(price).ThenBy(p => p.Id);

    /// <summary>
    /// The SQL ORDER BY key for a price sort: the displayed price, recomputed per row so the
    /// database can order without materialising the page.
    /// </summary>
    /// <remarks>
    /// <para>All rate arguments are already in display currency, so the ordering matches the prices
    /// the user sees.</para>
    ///
    /// <para><c>KaratFineness.*</c> are consts — the compiler bakes them in as literals.
    /// <c>KaratExtensions.GetFineness()</c> is a dictionary lookup and cannot be translated
    /// (Karat.cs), which is why the fineness table is mirrored here as a flat ternary chain. That
    /// mirror is pinned by <c>PriceSortFinenessChainTests</c>: unlike the sales-report chain this one
    /// ends in a real fineness rather than <c>0m</c>, so a missing karat sorts as 999‰ silver instead
    /// of failing loudly.</para>
    ///
    /// <para>IMPORTANT: the gold/silver SQL parameter types are inferred by EF Core 10 from the
    /// adjacent <c>Workmanship</c> column precision (currently <c>decimal(8,3)</c> in
    /// <c>ProductConfiguration</c> → max 99,999). Do not tighten <c>Workmanship</c> precision below
    /// <c>decimal(8,3)</c> without re-evaluating this expression.</para>
    ///
    /// <para><c>internal</c> rather than <c>private</c> so the chain test can reach it.</para>
    /// </remarks>
#pragma warning disable S3358 // EF LINQ expression trees require flat ternary chains
    internal static Expression<Func<Product, decimal?>> PriceSortExpression(
        decimal goldRate,
        decimal silverRate,
        decimal tryRate,
        decimal usdRate,
        decimal eurRate
    ) =>
        p =>
            p.PricingMode == PricingMode.GramBased
                ? (
                    p.Workmanship
                    + (
                        p.Purity == Karat.Karat8 ? KaratFineness.Karat8Fineness
                        : p.Purity == Karat.Karat10 ? KaratFineness.Karat10Fineness
                        : p.Purity == Karat.Karat14 ? KaratFineness.Karat14Fineness
                        : p.Purity == Karat.Karat18 ? KaratFineness.Karat18Fineness
                        : p.Purity == Karat.Karat21 ? KaratFineness.Karat21Fineness
                        : p.Purity == Karat.Karat22 ? KaratFineness.Karat22Fineness
                        : p.Purity == Karat.Karat24 ? KaratFineness.Karat24Fineness
                        : p.Purity == Karat.Silver800 ? KaratFineness.Silver800Fineness
                        : p.Purity == Karat.Silver835 ? KaratFineness.Silver835Fineness
                        : p.Purity == Karat.Silver925 ? KaratFineness.Silver925Fineness
                        : KaratFineness.Silver999Fineness
                    )
                )
                    * p.NetWeight
                    * (p.MetalType == MetalType.Gold ? goldRate : silverRate)
                    * (1 + p.ProfitMargin / 100m)
                : p.FixedCost
                    * (
                        p.FixedCostCurrency == DisplayCurrency.USD ? usdRate
                        : p.FixedCostCurrency == DisplayCurrency.EUR ? eurRate
                        : tryRate
                    )
                    * (1 + p.ProfitMargin / 100m);
#pragma warning restore S3358
}
