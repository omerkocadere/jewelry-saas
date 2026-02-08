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
/// - Uses large size (800x800px) for product detail view
/// - MainImageUrl is set from ProductImage with IsMainImage = true
/// - Images ordered by DisplayOrder for consistent gallery display
/// </para>
///
/// <para>
/// <b>Price Calculation:</b>
/// - Price = Cost * WeightInGrams * GoldPrice * (1 + ProfitMargin/100)
/// - Cost: milyem as decimal (e.g., 0.585 for 14K)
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
        var isOwner = currentUser.IsAuthenticated && currentUser.TenantId == product.TenantId;

        // Guard Clause: If access is not permitted, return immediately
        if (!IsAccessible(product, isOwner))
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

        // 5. Get Exchange Rate (moved here - less likely to fail)
        var rateResult = await exchangeRateService.GetCurrentGoldRateAsync();
        if (rateResult.IsFailure)
        {
            logger.LogError(
                "Failed to retrieve exchange rate for product {ProductId} access via ShortCode: {ShortCode}. Error: {Error}",
                product.Id,
                request.ShortCode,
                rateResult.Error
            );
        }

        // 6. Mapping & Enrichment
        var dto = product.Adapt<ProductDto>();

        // Domain Logic: Price Calculation
        // Price = Cost * WeightInGrams * GoldPrice * (1 + ProfitMargin/100)
        if (rateResult.IsSuccess)
        {
            dto.ExchangeRate = rateResult.Value;
            dto.Price = product.Cost * product.WeightInGrams * dto.ExchangeRate * (1 + product.ProfitMargin / 100);
        }

        // Security: never expose tenant name in public API responses
        dto.TenantName = null;
        dto.IsOwner = isOwner;

        // Enrichment: Images and Warnings
        EnrichImages(dto);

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

    private static bool IsAccessible(Product product, bool isOwner)
    {
        if (isOwner)
            return true;

        // More readable logic with pattern matching
        return product is { State: ProductState.Active, IsPublic: true, Tenant.AllowPublicProducts: true };
    }

    private void EnrichImages(ProductDto dto)
    {
        if (dto.Images is null || dto.Images.Count == 0)
            return;

        // Main Image URL (Optimized lookup)
        if (dto.Images.Find(i => i.DisplayOrder == 1)?.ImageKey is { } mainKey)
        {
            dto.MainImageUrl = s3ImageService.GetImageUrls(mainKey).Large;
        }

        // All Images URL Generation
        foreach (var img in dto.Images)
        {
            var urls = s3ImageService.GetImageUrls(img.ImageKey);
            img.MediumUrl = urls.Medium;
            img.LargeUrl = urls.Large;
        }
    }

    private static List<string> GetOwnerWarnings(Product product)
    {
        var warnings = new List<string>();

        if (product.State == ProductState.Draft)
            warnings.Add("Ürün Taslak durumunda ve halka açık erişime kapalı.");

        if (!product.IsPublic)
            warnings.Add("Ürün gizli olarak işaretlenmiş ve halka açık erişime kapalı.");

        if (product.Tenant is { AllowPublicProducts: false })
            warnings.Add("Mağaza yönetimi halka açık ürün erişimini devre dışı bırakmış.");

        return warnings;
    }
}
