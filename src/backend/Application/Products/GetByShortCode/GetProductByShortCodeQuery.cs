using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.GetByShortCode;

/// <summary>
/// Returns product details by short code for public or owner access (e.g., QR code redirects).
/// </summary>
/// <remarks>
/// Bypasses the global tenant filter to support cross-tenant public access.
/// Public access requires <c>Product.IsPublic = true</c> and <c>Tenant.AllowPublicProducts = true</c>.
/// Non-owners receive a calculated price but no cost-structure fields (ProfitMargin, Workmanship, FixedCost).
/// </remarks>
public sealed record GetProductByShortCodeQuery(string ShortCode) : IQuery<ProductDto>;

internal sealed class GetProductByShortCodeQueryHandler(
    IApplicationDbContext context,
    IExchangeRateService exchangeRateService,
    IShortCodeService shortCodeService,
    ICloudFrontSigningService cfSigningService,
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

        // 2. Data Fetching — ProjectToType<ProductDto> does a SQL projection (no Change Tracker,
        // no separate Adapt() call). TenantId/TenantAllowPublicProducts are mapped via [JsonIgnore]
        // DTO fields so we can do all auth checks purely on the DTO.
        var dto = await context
            .Products.IgnoreQueryFilters(["TenantFilter"]) // Disable only TenantFilter — SoftDelete remains active
            .Where(p => p.Id == decoded.ProductId && p.TenantId == decoded.TenantId)
            .ProjectToType<ProductDto>()
            .FirstOrDefaultAsync(cancellationToken);

        if (dto is null)
        {
            logger.LogWarning(
                "Product not found for ShortCode: {ShortCode}, TenantId: {TenantId}, ProductId: {ProductId}",
                request.ShortCode,
                decoded.TenantId,
                decoded.ProductId
            );
            return Result.Failure<ProductDto>(ProductErrors.QrCodeProductNotFound);
        }

        // 3. State Validation: Draft, Active, and Sold products can be returned to frontend.
        // Archived and Deleted products are not accessible via QR code.
        if (dto.State is not (ProductState.Draft or ProductState.Active or ProductState.Sold))
        {
            logger.LogInformation(
                "Product {ProductId} in state {State} cannot be accessed via QR code. ShortCode: {ShortCode}",
                dto.Id,
                dto.State,
                request.ShortCode
            );
            return Result.Failure<ProductDto>(ProductErrors.QrCodeProductNotFound);
        }

        // 4. Authorization Logic
        var isSuperAdmin = currentUser.IsSuperAdmin;
        var isOwner = currentUser.IsAuthenticated && currentUser.TenantId == dto.TenantId;

        // Guard Clause: If access is not permitted, return immediately
        if (!IsAccessible(dto, isOwner, isSuperAdmin))
        {
            logger.LogInformation(
                "Access denied to product {ProductId}. IsOwner: {IsOwner}, State: {State}, IsPublic: {IsPublic}, AllowPublicProducts: {AllowPublicProducts}",
                dto.Id,
                isOwner,
                dto.State,
                dto.IsPublic,
                dto.TenantAllowPublicProducts
            );
            return Result.Failure<ProductDto>(ProductErrors.QrCodeProductNotFound);
        }

        // 5. Mapping & Enrichment
        var tenantCurrency = dto.TenantPreferredCurrency;
        var metalRates = await exchangeRateService.GetMetalRatesAsync(tenantCurrency, cancellationToken);
        var conversionRates = await exchangeRateService.GetConversionRatesAsync(tenantCurrency, cancellationToken);

        var priceCtx = new PriceCalculationContext(metalRates, tenantCurrency, conversionRates);

        (dto.Price, dto.CurrencyCode) = ProductEnrichment.CalculatePrice(dto, dto.ProfitMargin ?? 0, priceCtx);

        ProductEnrichment.EnrichMetalRateDisplay(dto, priceCtx);
        ProductEnrichment.EnrichCategoryName(dto, localizer);
        ProductEnrichment.EnrichDetailImages(dto, cfSigningService);

        dto.IsOwner = isOwner;

        if (!isOwner && !isSuperAdmin)
        {
            // Null cost-structure fields to prevent reverse-engineering the store's pricing model.
            // IMPORTANT: this block MUST remain after CalculatePrice — FixedCostInfo (used inside
            // CalculatePrice) is a computed property derived from FixedCost + FixedCostCurrency.
            // Moving this block above the price calculation would silently produce a zero price
            // for all FixedCost products with no exception or log.
            // Note: Workmanship is only non-null for GramBased (weight-based) products; the assignments below are
            // no-ops for FixedCost products, but kept here for explicit parity.
            dto.ProfitMargin = null;
            dto.Workmanship = null;
            dto.FixedCost = null;
            dto.FixedCostCurrency = DisplayCurrency.None;
            // MetalRateProvider reveals the active upstream data source (Harem / Altinkaynak);
            // this is operational telemetry and must not be surfaced to anonymous callers.
            dto.MetalRateProvider = null;
        }

        if (isOwner)
        {
            dto.AccessWarnings = GetOwnerWarnings(dto);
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

    private static bool IsAccessible(ProductDto dto, bool isOwner, bool isSuperAdmin)
    {
        // SuperAdmin can always access any product for platform management
        if (isSuperAdmin || isOwner)
            return true;

        // More readable logic with pattern matching
        // Both Active and Sold products are publicly accessible (customers can scan sold items to verify)
        return dto
            is { State: ProductState.Active or ProductState.Sold, IsPublic: true, TenantAllowPublicProducts: true };
    }

    private List<string> GetOwnerWarnings(ProductDto dto)
    {
        List<string> warnings = [];

        if (dto.State == ProductState.Draft)
            warnings.Add(
                localizer["Product.AccessWarning.Draft", "Product is in Draft status and not accessible to the public."]
            );

        if (!dto.IsPublic)
            warnings.Add(localizer["Product.AccessWarning.NotPublic", "Product is not marked as public."]);

        if (!dto.TenantAllowPublicProducts)
            warnings.Add(
                localizer["Product.AccessWarning.TenantDisabled", "The store does not allow public products."]
            );

        return warnings;
    }
}
