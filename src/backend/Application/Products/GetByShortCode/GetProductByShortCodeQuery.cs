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
        // Decode short code to get (TenantId, ProductId)
        (int tenantId, int productId) decodedIds;
        try
        {
            decodedIds = shortCodeService.Decode(request.ShortCode);
        }
        catch (ArgumentException)
        {
            return Result.Failure<ProductDto>(ProductErrors.InvalidShortCode);
        }

        // Get current gold exchange rate
        var rateResult = await exchangeRateService.GetCurrentGoldRateAsync();
        if (rateResult.IsFailure)
        {
            return Result.Failure<ProductDto>(rateResult.Error);
        }

        var exchangeRate = rateResult.Value;

        // Query product - bypass tenant filter for public access check
        var product = await context
            .Products.IgnoreQueryFilters()
            .Include(p => p.Tenant)
            .Include(p => p.Category)
            .Include(p => p.Images.OrderBy(i => i.DisplayOrder))
            .Where(p => !p.IsDeleted) // Still respect soft-delete
            .FirstOrDefaultAsync(
                p => p.Id == decodedIds.productId && p.TenantId == decodedIds.tenantId,
                cancellationToken
            );

        if (product is null)
        {
            return Result.Failure<ProductDto>(ProductErrors.GetByShortCodeNotFound);
        }

        // Check visibility permissions
        var isOwner = currentUser.IsAuthenticated && currentUser.TenantId == product.TenantId;
        var isPubliclyAccessible = product.IsPublic && product.Tenant!.AllowPublicProducts;

        if (!isOwner && !isPubliclyAccessible)
        {
            return Result.Failure<ProductDto>(ProductErrors.NotPublic);
        }

        // Map entity to DTO
        var dto = product.Adapt<ProductDto>();

        // Set calculated properties
        dto.ExchangeRate = exchangeRate;
        dto.Price = product.UnitPrice * exchangeRate;

        // Build S3 URLs for images (large size for detail view - 800x800px)
        if (product.Images.Count != 0)
        {
            // Set MainImageUrl to Large
            if (!string.IsNullOrEmpty(dto.MainImageKey))
            {
                dto.MainImageUrl = s3ImageService.GetImageUrls(dto.MainImageKey).Large;
            }

            // ImageUrls: Large (800x800) for gallery display
            dto.ImageUrls = [.. product.Images.Select(img => s3ImageService.GetImageUrls(img.ImageKey).Large)];
        }

        return Result.Success(dto);
    }
}
