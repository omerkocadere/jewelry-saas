using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Mapster configuration for Product entity mapping.
/// Maps Product domain entity to ProductDto for API responses.
/// </summary>
/// <remarks>
/// <para>
/// <b>Image Mapping Strategy:</b>
/// Product.Images (collection) → ProductDto.ImageUrls (array of S3 ImageKeys)
/// ImageKeys are mapped here, then converted to full S3 URLs in query handlers via IS3ImageService.
/// Main image is identified by IsMainImage flag and processed separately.
/// </para>
///
/// <para>
/// <b>Runtime-Calculated Fields:</b>
/// Price and ExchangeRate are intentionally ignored in mapping because they are:
/// <list type="bullet">
///   <item><description>Calculated at query time based on current gold rates</description></item>
///   <item><description>Set manually in CQRS query handlers after entity mapping</description></item>
///   <item><description>Never stored in database (always fresh calculation)</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>S3 URL Generation:</b>
/// ImageKeys are plain S3 object keys (e.g., "tenant1/products/123/abc123").
/// Full URLs generated via IS3ImageService.GetImageUrls(imageKey) in query handlers.
/// </para>
/// </remarks>
public class ProductMappingConfig : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config
            .NewConfig<Product, ProductDto>()
            // Category name from navigation property
            .Map(d => d.CategoryName, s => s.Category != null ? s.Category.Name : string.Empty)
            // Tenant name from navigation property
            .Map(d => d.TenantName, s => s.Tenant != null ? s.Tenant.Name : string.Empty)
            // Map ImageKeys from ProductImage collection (S3 keys)
            .Map(d => d.ImageUrls, s => s.Images.OrderBy(i => i.DisplayOrder).Select(i => i.ImageKey).ToArray())
            // Map MainImageKey for efficient MainImageUrl generation
            .Map(d => d.MainImageKey, s => s.Images.Where(i => i.IsMainImage).Select(i => i.ImageKey).FirstOrDefault());
    }
}
