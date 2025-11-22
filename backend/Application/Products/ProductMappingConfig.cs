using KuyumSmart.Application.Products.Common;

namespace KuyumSmart.Application.Products;

/// <summary>
/// Mapster configuration for Product entity mapping
/// Maps Id -> UrunId for API compatibility
/// </summary>
public class ProductMappingConfig : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<Domain.Products.Product, ProductDto>().Map(dest => dest.UrunId, src => src.Id);
    }
}
