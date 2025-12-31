using KuyumSmart.Application.Products.CreateProduct;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

public class ProductMappingConfig : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<CreateProductCommand, Product>().Ignore(dest => dest.Images);

        // Map Product to ProductDto (detail view - includes all images)
        config
            .NewConfig<Product, ProductDto>()
            .Map(dest => dest.Images, src => src.Images.OrderBy(i => i.DisplayOrder));

        // Map Product to ProductSummaryDto (list view - lightweight)
        config
            .NewConfig<Product, ProductSummaryDto>()
            .Map(
                dest => dest.MainImageKey,
                src => src.Images.Where(i => i.DisplayOrder == 1).Select(i => i.ImageKey).FirstOrDefault()
            );
    }
}
