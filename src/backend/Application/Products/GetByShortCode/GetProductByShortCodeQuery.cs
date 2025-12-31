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
/// - Price = UnitPrice * ExchangeRate
/// - UnitPrice already includes profit margin (set during creation)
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
    ICurrentUser currentUser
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
            return Result.Failure<ProductDto>(ProductErrors.InvalidShortCode);
        }

        // 2. Get Exchange Rate
        var rateResult = await exchangeRateService.GetCurrentGoldRateAsync();
        if (rateResult.IsFailure)
        {
            return Result.Failure<ProductDto>(rateResult.Error);
        }

        // 3. Data Fetching (sequential to avoid DbContext concurrency)
        var product = await context
            .Products.AsNoTracking() // Performance boost for read-only queries (disables Change Tracker)
            .IgnoreQueryFilters()
            .Include(p => p.Tenant)
            .Include(p => p.Category)
            .Include(p => p.Images.OrderBy(i => i.DisplayOrder))
            .Where(p => !p.IsDeleted)
            .FirstOrDefaultAsync(p => p.Id == decoded.ProductId && p.TenantId == decoded.TenantId, cancellationToken);

        if (product is null)
            return Result.Failure<ProductDto>(ProductErrors.GetByShortCodeNotFound);

        // 4. Authorization Logic
        var isOwner = currentUser.IsAuthenticated && currentUser.TenantId == product.TenantId;

        // Guard Clause: If access is not permitted, return immediately
        if (!IsAccessible(product, isOwner))
        {
            return Result.Failure<ProductDto>(ProductErrors.ProductNotAccessible);
        }

        // 5. Mapping & Enrichment
        var dto = product.Adapt<ProductDto>();

        // Domain Logic: Price Calculation
        dto.ExchangeRate = rateResult.Value;
        dto.Price = product.SellingWeight * dto.ExchangeRate;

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

        var stateWarning = product.State switch
        {
            ProductState.Draft => "Ürün Taslak durumunda ve halka açık erişime kapalı.",
            ProductState.Archived => "Ürün Arşivlenmiş durumda ve halka açık erişime kapalı.",
            _ => null,
        };

        if (stateWarning != null)
            warnings.Add(stateWarning);

        if (!product.IsPublic)
            warnings.Add("Ürün gizli olarak işaretlenmiş ve halka açık erişime kapalı.");

        if (product.Tenant is { AllowPublicProducts: false })
            warnings.Add("Mağaza yönetimi halka açık ürün erişimini devre dışı bırakmış.");

        return warnings;
    }
}
