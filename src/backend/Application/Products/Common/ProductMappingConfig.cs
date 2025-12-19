using KuyumSmart.Application.Products.CreateProduct;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

public class ProductMappingConfig : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<CreateProductCommand, Product>().Ignore(dest => dest.Images);

        // Map Product to ProductDto with ordered images
        config
            .NewConfig<Product, ProductDto>()
            .Map(dest => dest.Images, src => src.Images.OrderBy(i => i.DisplayOrder));
    }
}
