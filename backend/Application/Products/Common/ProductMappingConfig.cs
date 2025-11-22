using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Mapster configuration for Product entity mapping
/// Maps Id -> UrunId for API compatibility
/// Converts Fotograf byte[] -> Base64 string
/// </summary>
public class ProductMappingConfig : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config
            .NewConfig<Product, ProductDto>()
            .Map(dest => dest.UrunId, src => src.Id)
            .Map(dest => dest.Fotograf, src => src.Fotograf != null ? Convert.ToBase64String(src.Fotograf) : null);
    }
}
