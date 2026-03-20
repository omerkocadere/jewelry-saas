using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.GetByShortCode;

/// <summary>
/// Query to retrieve a product by its short code (for public/anonymous access via QR codes).
/// </summary>
/// <remarks>
/// <para>
/// <b>Public Access Rules:</b>
/// - Product.IsPublic = true AND Tenant.AllowPublicProducts = true
/// - OR authenticated user's TenantId matches product's TenantId (owner access)
/// </para>
///
/// <para>
/// <b>Image Handling:</b>
/// - Returns S3 direct URLs for all product images (via IS3ImageService.GetImageUrls())
/// - Uses large size (longest-side max 800px) for product detail view
/// - MainImageUrl is set from ProductImage with DisplayOrder == 1 (first image)
/// - Images ordered by DisplayOrder for consistent gallery display
/// </para>
///
/// <para>
/// <b>Price Calculation:</b>
/// - Price = Cost * WeightInGrams * GoldPrice * (1 + ProfitMargin/100)
/// - Cost = WorkmanshipRate + KaratFineness.GetFineness(Purity) (e.g., 15.001 + 0.585 for 14K)
/// - GoldPrice: current exchange rate from IExchangeRateService
/// - ProfitMargin: percentage (e.g., 15.00 for 15% markup)
/// </para>
///
/// <para>
/// <b>Tenant Isolation:</b>
/// - Manually checks decoded tenantId (short code contains tenantId + productId)
/// - Global filter NOT applied here because we need cross-tenant access for public products
/// - Uses IgnoreQueryFilters() to bypass tenant filter
/// </para>
/// </remarks>
public sealed record GetProductByShortCodeQuery(string ShortCode) : IQuery<ProductDto>;

internal sealed class GetProductByShortCodeQueryHandler(
    IApplicationDbContext context,
    IExchangeRateService exchangeRateService,
    IShortCodeService shortCodeService,
    IS3ImageService s3ImageService,
    ICurrentUser currentUser,
    ILocalizer localizer,
    ILogger<GetProductByShortCodeQueryHandler> logger
) : IQueryHandler<GetProductByShortCodeQuery, ProductDto>
{
    public async Task<Result<ProductDto>> Handle(
        GetProductByShortCodeQuery request,
        CancellationToken cancellationToken
    )
    {
        // 1. Decode & Validation
        if (!TryDecodeShortCode(request.ShortCode, out var decoded))
        {
            logger.LogWarning("Invalid short code format: {ShortCode}", request.ShortCode);
            return Result.Failure<ProductDto>(ProductErrors.QrCodeProductNotFound);
        }

        // 2. Data Fetching (sequential to avoid DbContext concurrency)
        var product = await context
            .Products.AsNoTracking() // Performance boost for read-only queries (disables Change Tracker)
            .IgnoreQueryFilters(["TenantFilter"]) // Disable only the TenantFilter (SoftDelete remains active)
            .Include(p => p.Tenant)
            .Include(p => p.Category)
            .Include(p => p.Store)
            .Include(p => p.Images.OrderBy(i => i.DisplayOrder))
            .FirstOrDefaultAsync(p => p.Id == decoded.ProductId && p.TenantId == decoded.TenantId, cancellationToken);

        if (product is null)
        {
            logger.LogWarning(
                "Product not found for ShortCode: {ShortCode}, TenantId: {TenantId}, ProductId: {ProductId}",
                request.ShortCode,
                decoded.TenantId,
                decoded.ProductId
            );
            return Result.Failure<ProductDto>(ProductErrors.QrCodeProductNotFound);
        }

        // 3. State Validation: Only Draft and Active products can be returned to frontend
        if (product.State is not (ProductState.Draft or ProductState.Active))
        {
            logger.LogInformation(
                "Product {ProductId} in state {State} cannot be accessed via QR code. ShortCode: {ShortCode}",
                product.Id,
                product.State,
                request.ShortCode
            );
            return Result.Failure<ProductDto>(ProductErrors.QrCodeProductNotFound);
        }

        // 4. Authorization Logic
        var isSuperAdmin = currentUser.IsSuperAdmin;
        var isOwner = currentUser.IsAuthenticated && currentUser.TenantId == product.TenantId;

        // Guard Clause: If access is not permitted, return immediately
        if (!IsAccessible(product, isOwner, isSuperAdmin))
        {
            logger.LogInformation(
                "Access denied to product {ProductId}. IsOwner: {IsOwner}, State: {State}, IsPublic: {IsPublic}, AllowPublicProducts: {AllowPublicProducts}",
                product.Id,
                isOwner,
                product.State,
                product.IsPublic,
                product.Tenant?.AllowPublicProducts
            );
            return Result.Failure<ProductDto>(ProductErrors.QrCodeProductNotFound);
        }

        // 5. Mapping & Enrichment
        var dto = product.Adapt<ProductDto>();
        dto.CategoryName = localizer[$"Category.{dto.CategoryCode}.Name", dto.CategoryName];

        // Load tenant's currency then fetch gold + fiat in one sequential call.
        // Uses product.TenantId (not currentUser) — this endpoint serves public/anonymous access.
        var tenantCurrency = await context.GetDisplayCurrencyAsync(product.TenantId, cancellationToken);

        var (goldRate, currencyRate) = await exchangeRateService.GetRatesForDisplayAsync(
            tenantCurrency,
            logger,
            cancellationToken
        );

        // Price calculation: TRY first, then convert to tenant's display currency
        // ProfitMargin is guaranteed non-null here because dto is mapped from the entity (before security stripping)
        (dto.Price, dto.CurrencyCode) = ProductEnrichment.CalculateDisplayPrice(
            dto.WorkmanshipRate,
            dto.Purity,
            dto.NetWeight,
            goldRate,
            dto.ProfitMargin ?? 0,
            tenantCurrency,
            currencyRate
        );
        dto.GoldRateDisplay = goldRate.HasValue
            ? ProductEnrichment.ConvertToDisplayCurrency(goldRate.Value, tenantCurrency, currencyRate).Price
            : null;

        // Image URL enrichment
        ProductEnrichment.EnrichDetailImages(dto, s3ImageService);

        // Security: never expose tenant name in public API responses
        dto.TenantName = null;
        dto.IsOwner = isOwner;

        // Security: profit margin is commercially sensitive; expose only to product owner or SuperAdmin.
        if (!isOwner && !isSuperAdmin)
        {
            dto.ProfitMargin = null;
        }

        if (isOwner)
        {
            dto.AccessWarnings = GetOwnerWarnings(product);
        }

        return Result.Success(dto);
    }

    // --- Helper Methods (Private Implementation Details) ---

    private bool TryDecodeShortCode(string shortCode, out (int TenantId, int ProductId) result)
    {
        try
        {
            result = shortCodeService.Decode(shortCode);
            return true;
        }
        catch (ArgumentException)
        {
            result = default;
            return false;
        }
    }

    private static bool IsAccessible(Product product, bool isOwner, bool isSuperAdmin)
    {
        // SuperAdmin can always access any product for platform management
        if (isSuperAdmin || isOwner)
            return true;

        // More readable logic with pattern matching
        return product is { State: ProductState.Active, IsPublic: true, Tenant.AllowPublicProducts: true };
    }

    private List<string> GetOwnerWarnings(Product product)
    {
        List<string> warnings = [];

        if (product.State == ProductState.Draft)
            warnings.Add(
                localizer["Product.AccessWarning.Draft", "Product is in Draft status and not accessible to the public."]
            );

        if (!product.IsPublic)
            warnings.Add(localizer["Product.AccessWarning.NotPublic", "Product is not marked as public."]);

        if (product.Tenant is { AllowPublicProducts: false })
            warnings.Add(
                localizer["Product.AccessWarning.TenantDisabled", "The store does not allow public products."]
            );

        return warnings;
    }
}
