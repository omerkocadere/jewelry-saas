using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Mapster configuration for Product entity mapping.
/// Maps Product domain entity to ProductDto for API responses.
/// </summary>
/// <remarks>
/// <para>
/// <b>Image Mapping Strategy:</b>
/// Product.Images (collection) → ProductDto.ImageUrls (array of CloudFront URLs)
/// Main image is extracted separately for thumbnail display in product lists.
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
/// <b>Migration Note:</b>
/// Old ImageBase64 mapping from Product.Image byte[] is removed.
/// New image URLs are constructed from ProductImage.ImageKey + CloudFront domain.
/// This is handled in query handlers, not in Mapster config.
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
            // Image URLs are mapped manually in query handlers because they require CloudFront domain
            // Cannot be mapped here since domain configuration is not available in Mapster config
            .Ignore(d => d.MainImageUrl)
            .Ignore(d => d.ImageUrls)
            // Price and ExchangeRate are calculated at runtime based on current gold rates
            // Set manually in GetProductByShortCodeQueryHandler and GetProductsQueryHandler
            .Ignore(d => d.Price)
            .Ignore(d => d.ExchangeRate);
    }
}
