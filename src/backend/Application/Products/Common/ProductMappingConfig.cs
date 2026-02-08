using KuyumSmart.Application.Products.CreateProduct;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

public class ProductMappingConfig : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        // Ignore Images collection when creating Product from command (handled separately)
        config.NewConfig<CreateProductCommand, Product>().Ignore(dest => dest.Images);

        // Map first image ordered by DisplayOrder as MainImageKey for list view
        config
            .NewConfig<Product, ProductSummaryDto>()
            .Map(
                dest => dest.MainImageKey,
                src => src.Images.OrderBy(i => i.DisplayOrder).Select(i => i.ImageKey).FirstOrDefault()
            );

        // Map Images collection with DisplayOrder sorting for detail view
        config
            .NewConfig<Product, ProductDto>()
            .Map(dest => dest.Images, src => src.Images.OrderBy(i => i.DisplayOrder));
    }
}
