using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.ScanProduct;

/// <summary>
/// Unified barcode/QR scan endpoint. Discriminates between Sqids ShortCodes and legacy CustomBarcodes
/// using in-memory round-trip validation (zero DB queries for discrimination).
/// <list type="bullet">
///   <item>ShortCode → cross-tenant lookup (bypasses tenant filter).</item>
///   <item>CustomBarcode → tenant-scoped lookup (requires authentication, uses tenant filter).</item>
/// </list>
/// </summary>
public sealed record ScanProductQuery(string Code) : IQuery<ProductDto>;

internal sealed class ScanProductQueryHandler(
    IApplicationDbContext context,
    IShortCodeService shortCodeService,
    IExchangeRateService exchangeRateService,
    ICloudFrontSigningService cfSigningService,
    ICurrentUser currentUser,
    ILocalizer localizer,
    ILogger<ScanProductQueryHandler> logger
) : IQueryHandler<ScanProductQuery, ProductDto>
{
    public async Task<Result<ProductDto>> Handle(ScanProductQuery request, CancellationToken cancellationToken)
    {
        var code = request.Code?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(code))
            return Result.Failure<ProductDto>(ProductErrors.ScanProductNotFound);

        // Round-trip validation: if Encode(Decode(code)) == code, it's a genuine ShortCode
        if (shortCodeService.TryDecode(code, out _, out _))
        {
            var shortCodeResult = await LookupByShortCodeAsync(code, cancellationToken);

            // Fallback: a CustomBarcode may coincidentally pass Sqids round-trip validation.
            // If the ShortCode lookup found nothing, try CustomBarcode before giving up.
            if (shortCodeResult.IsFailure)
            {
                var barcodeResult = await LookupByCustomBarcodeAsync(code, cancellationToken);
                if (barcodeResult.IsSuccess)
                    return barcodeResult;
            }

            return shortCodeResult;
        }

        // Not a ShortCode → treat as CustomBarcode (requires authentication for tenant scoping)
        return await LookupByCustomBarcodeAsync(code, cancellationToken);
    }

    private async Task<Result<ProductDto>> LookupByShortCodeAsync(string shortCode, CancellationToken cancellationToken)
    {
        var normalizedShortCode = shortCode.ToLowerInvariant();

        var dto = await context
            .Products.IgnoreQueryFilters(["TenantFilter"])
            .Where(p => p.ShortCode == normalizedShortCode)
            .ProjectToType<ProductDto>()
            .FirstOrDefaultAsync(cancellationToken);

        if (dto is null)
            return Result.Failure<ProductDto>(ProductErrors.ScanProductNotFound);

        if (dto.State is not (ProductState.Draft or ProductState.Active or ProductState.Sold))
            return Result.Failure<ProductDto>(ProductErrors.ScanProductNotFound);

        var isOwner = currentUser.IsAuthenticated && currentUser.TenantId == dto.TenantId;
        var isSuperAdmin = currentUser.IsSuperAdmin;

        if (
            !isSuperAdmin
            && !isOwner
            && dto
                is not {
                    State: ProductState.Active or ProductState.Sold,
                    IsPublic: true,
                    TenantAllowPublicProducts: true
                }
        )
        {
            return Result.Failure<ProductDto>(ProductErrors.ScanProductNotFound);
        }

        await EnrichDtoAsync(dto, cancellationToken);

        dto.IsOwner = isOwner;

        if (isOwner)
        {
            dto.AccessWarnings = GetOwnerWarnings(dto);
        }

        if (!isOwner && !isSuperAdmin)
        {
            NullConfidentialFields(dto);
        }

        return dto;
    }

    private async Task<Result<ProductDto>> LookupByCustomBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken
    )
    {
        if (!currentUser.IsAuthenticated)
            return Result.Failure<ProductDto>(ProductErrors.ScanRequiresAuthentication);

        if (currentUser.TenantId is null)
            return Result.Failure<ProductDto>(ProductErrors.ScanRequiresTenantContext);

        // Global tenant filter automatically scopes to current tenant
        var dto = await context
            .Products.Where(p =>
                p.CustomBarcode == barcode
                && (p.State == ProductState.Draft || p.State == ProductState.Active || p.State == ProductState.Sold)
            )
            .ProjectToType<ProductDto>()
            .FirstOrDefaultAsync(cancellationToken);

        if (dto is null)
        {
            logger.LogInformation(
                "Custom barcode '{Barcode}' not found for tenant {TenantId}",
                barcode,
                currentUser.TenantId
            );
            return Result.Failure<ProductDto>(ProductErrors.ScanProductNotFound);
        }

        await EnrichDtoAsync(dto, cancellationToken);
        dto.IsOwner = true;
        dto.AccessWarnings = GetOwnerWarnings(dto);

        return dto;
    }

    private async Task EnrichDtoAsync(ProductDto dto, CancellationToken cancellationToken)
    {
        var tenantCurrency = dto.TenantPreferredCurrency;
        var metalRatesTask = exchangeRateService.GetMetalRatesAsync(tenantCurrency, cancellationToken);
        var conversionRatesTask = exchangeRateService.GetConversionRatesAsync(tenantCurrency, cancellationToken);
        await Task.WhenAll(metalRatesTask, conversionRatesTask);

        var priceCtx = new PriceCalculationContext(metalRatesTask.Result, tenantCurrency, conversionRatesTask.Result);

        (dto.Price, dto.CurrencyCode) = ProductEnrichment.CalculatePrice(dto, dto.ProfitMargin ?? 0, priceCtx);
        ProductEnrichment.EnrichMetalRateDisplay(dto, priceCtx);
        ProductEnrichment.EnrichCategoryName(dto, localizer);
        ProductEnrichment.EnrichDetailImages(dto, cfSigningService);
    }

    private static void NullConfidentialFields(ProductDto dto)
    {
        dto.ProfitMargin = null;
        dto.Workmanship = null;
        dto.FixedCost = null;
        dto.FixedCostCurrency = DisplayCurrency.None;
        dto.MetalRateProvider = null;
        dto.CustomBarcode = null;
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
