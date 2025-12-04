using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Mapster configuration for Product entity mapping.
/// </summary>
public class ProductMappingConfig : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config
            .NewConfig<Product, ProductDto>()
            .Map(d => d.ImageBase64, s => s.Image != null ? Convert.ToBase64String(s.Image) : null)
            .Map(d => d.TenantName, s => s.Tenant != null ? s.Tenant.Name : string.Empty)
            // Price ve ExchangeRate runtime'da set edilecek
            .Ignore(d => d.Price)
            .Ignore(d => d.ExchangeRate);
    }
}
