using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.GetById;

/// <summary>
/// Query to retrieve a single product by ID with full image details.
/// </summary>
/// <remarks>
/// <para>
/// <b>Returns:</b>
/// - ProductDto with Images collection (all size variants: Small, Medium, Large, Original)
/// - ImageUrls contains Large (800x800px) URLs for gallery
/// - Used for product detail pages where all image sizes are needed (gallery, zoom, download)
/// </para>
///
/// <para>
/// <b>Tenant Isolation:</b>
/// - Automatically filtered by global query filter (ApplicationDbContext)
/// - SuperAdmin sees all products (filter bypassed when TenantId = null)
/// </para>
///
/// <para>
/// <b>Image Handling:</b>
/// - Returns S3 direct URLs for all image sizes (via IS3ImageService.GetImageUrls())
/// - Images ordered by DisplayOrder
/// - MainImageUrl set to Large (800x800) for detail view
/// </para>
///
/// <para>
/// <b>Price Calculation:</b>
/// - Price = UnitPrice * ExchangeRate
/// - UnitPrice already includes profit margin (set during creation)
/// </para>
/// </remarks>
public sealed record GetProductByIdQuery(int Id) : IQuery<ProductDto>;

internal sealed class GetProductByIdQueryHandler(
    IApplicationDbContext context,
    IExchangeRateService exchangeRateService,
    IS3ImageService s3ImageService
) : IQueryHandler<GetProductByIdQuery, ProductDto>
{
    public async Task<Result<ProductDto>> Handle(GetProductByIdQuery request, CancellationToken cancellationToken)
    {
        // Get current gold exchange rate
        var rateResult = await exchangeRateService.GetCurrentGoldRateAsync();
        if (rateResult.IsFailure)
        {
            return Result.Failure<ProductDto>(rateResult.Error);
        }

        var exchangeRate = rateResult.Value;

        // Query product with all navigation properties
        // Note: TenantId filtering handled by global query filter
        var product = await context
            .Products.Include(p => p.Category)
            .Include(p => p.Tenant)
            .Include(p => p.Images.OrderBy(i => i.DisplayOrder))
            .FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken);

        if (product is null)
        {
            return Result.Failure<ProductDto>(ProductErrors.GetByIdNotFound);
        }

        // Map entity to DTO using Mapster (same as GetProductsQuery pattern)
        var dto = product.Adapt<ProductDto>();

        // Set calculated properties
        dto.ExchangeRate = exchangeRate;
        dto.Price = product.UnitPrice * exchangeRate;

        // Enrich with S3 image URLs
        if (product.Images.Count != 0)
        {
            // Set MainImageUrl to Large for detail view
            if (!string.IsNullOrEmpty(dto.MainImageKey))
            {
                dto.MainImageUrl = s3ImageService.GetImageUrls(dto.MainImageKey).Large;
            }

            // ImageUrls: Large (800x800) for gallery display
            dto.ImageUrls = [.. product.Images.Select(img => s3ImageService.GetImageUrls(img.ImageKey).Large)];

            // Images: Full details with all size variants (for frontend flexibility)
            dto.Images = product
                .Images.Select(img =>
                {
                    var urls = s3ImageService.GetImageUrls(img.ImageKey);
                    return new ProductImageDto
                    {
                        ImageKey = img.ImageKey,
                        SmallUrl = urls.Small,
                        MediumUrl = urls.Medium,
                        LargeUrl = urls.Large,
                        OriginalUrl = urls.Original,
                        DisplayOrder = img.DisplayOrder,
                        IsMainImage = img.IsMainImage,
                    };
                })
                .ToList();
        }

        return Result.Success(dto);
    }
}
