using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.ScanProduct;

/// <summary>
/// Unified barcode/QR scan endpoint. Dispatches to one of three lookup paths:
/// <list type="bullet">
///   <item><see cref="ScanCodeType.ProductCode"/> → tenant-scoped point lookup on product Code.</item>
///   <item><see cref="ScanCodeType.Auto"/> + Sqids round-trip passes → cross-tenant point lookup by decoded product ID.</item>
///   <item><see cref="ScanCodeType.Auto"/> + Sqids round-trip fails → tenant-scoped lookup by CustomBarcode or product Code.</item>
/// </list>
/// </summary>
public sealed record ScanProductQuery(string Code, ScanCodeType CodeType = ScanCodeType.Auto) : IQuery<ProductDto>;

internal sealed class ScanProductQueryHandler(
    IApplicationDbContext context,
    IShortCodeService shortCodeService,
    IExchangeRateService exchangeRateService,
    ICloudFrontSigningService cfSigningService,
    ICurrentUser currentUser,
    ILocalizer localizer
) : IQueryHandler<ScanProductQuery, ProductDto>
{
    public async Task<Result<ProductDto>> Handle(ScanProductQuery request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Code))
            return Result.Failure<ProductDto>(ProductErrors.ScanProductNotFound);

        var code = request.Code.Trim();

        // Caller already knows the value is a product Code — skip Sqids detection entirely.
        if (request.CodeType == ScanCodeType.ProductCode)
            return await LookupTenantScopedAsync(code, productCodeOnly: true, cancellationToken);

        // Sqids round-trip: if it decodes cleanly the value is definitively a ShortCode — not a
        // CustomBarcode that happens to share the Sqids alphabet. Use the decoded IDs for a PK
        // lookup instead of a cross-tenant string scan.
        if (shortCodeService.TryDecode(code, out int tenantId, out int productId))
            return await LookupByShortCodeAsync(tenantId, productId, cancellationToken);

        return await LookupTenantScopedAsync(code, productCodeOnly: false, cancellationToken);
    }

    /// <summary>
    /// Cross-tenant point lookup using the IDs decoded from the ShortCode.
    /// One PK seek — no string matching, no ORDER BY.
    /// Applies public-visibility access rules for non-owner callers.
    /// </summary>
    private async Task<Result<ProductDto>> LookupByShortCodeAsync(
        int tenantId,
        int productId,
        CancellationToken cancellationToken
    )
    {
        var dto = await context
            .Products.IgnoreQueryFilters([QueryFilters.Tenant])
            .OnlyScannable()
            .Where(p => p.Id == productId && p.TenantId == tenantId)
            .ProjectToType<ProductDto>()
            .FirstOrDefaultAsync(cancellationToken);

        if (dto is null)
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
            dto.AccessWarnings = GetOwnerWarnings(dto);

        if (!isOwner && !isSuperAdmin)
            NullConfidentialFields(dto);

        return dto;
    }

    /// <summary>
    /// Tenant-scoped lookup. Tenant isolation is enforced by the EF Core global query filter.
    /// <paramref name="productCodeOnly"/> skips CustomBarcode matching when the caller already
    /// knows the value is a product Code; otherwise both CustomBarcode and Code are checked,
    /// with CustomBarcode taking priority.
    /// </summary>
    private async Task<Result<ProductDto>> LookupTenantScopedAsync(
        string code,
        bool productCodeOnly,
        CancellationToken cancellationToken
    )
    {
        if (!currentUser.IsAuthenticated)
            return Result.Failure<ProductDto>(ProductErrors.ScanRequiresAuthentication);

        if (currentUser.TenantId is null)
            return Result.Failure<ProductDto>(ProductErrors.ScanRequiresTenantContext);

        var query = context.Products.OnlyScannable();

        query = productCodeOnly
            ? query.Where(p => p.Code == code)
            : query.Where(p => p.CustomBarcode == code || p.Code == code).OrderBy(p => p.CustomBarcode == code ? 0 : 1); // CustomBarcode takes priority

        var dto = await query.ProjectToType<ProductDto>().FirstOrDefaultAsync(cancellationToken);

        if (dto is null)
            return Result.Failure<ProductDto>(ProductErrors.ScanProductNotFound);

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
        dto.FixedCostCurrency = null;
        dto.MetalRateProvider = null;
        dto.CustomBarcode = null;

        // A Sold product may still be publicly scannable (OnlyScannable admits Active + Sold),
        // so a stranger scanning the QR of a sold piece would otherwise see the realized sale
        // price and — worse — the salesperson's name (employee PII). Strip the whole sale block
        // for non-owners; the State itself may remain, but the who/how-much must not leak.
        dto.SoldPrice = null;
        dto.SoldCurrencyCode = null;
        dto.SoldAt = null;
        dto.SoldByUserId = null;
        dto.SoldByUserFullName = null;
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
