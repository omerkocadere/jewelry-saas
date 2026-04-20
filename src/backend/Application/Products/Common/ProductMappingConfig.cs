using KuyumSmart.Application.Products.CreateProduct;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

public class ProductMappingConfig : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        // Ignore Images collection when creating Product from command (handled separately)
        config.NewConfig<CreateProductCommand, Product>().Ignore(dest => dest.Images);

        // Map first image ordered by DisplayOrder as MainImageKey for list view.
        // FixedCostInfo is a computed read-only property (no setter) — explicitly ignored to prevent
        // a future setter addition from causing an untranslatable EF Core expression-tree error.
        config
            .NewConfig<Product, ProductSummaryDto>()
            .Map(
                dest => dest.MainImageKey,
                src => src.Images.OrderBy(i => i.DisplayOrder).Select(i => i.ImageKey).FirstOrDefault()
            )
            .Ignore(dest => dest.FixedCostInfo!);

        // Map Images collection with DisplayOrder sorting for detail view.
        // All Tenant-derived fields are projected via SQL JOIN — avoids extra DB round-trips in handlers.
        // FixedCostInfo is a computed read-only property (no setter) — explicitly ignored to prevent
        // a future setter addition from causing an untranslatable EF Core expression-tree error.
        config
            .NewConfig<Product, ProductDto>()
            .Map(dest => dest.Images, src => src.Images.OrderBy(i => i.DisplayOrder))
            .Map(
                dest => dest.TenantPreferredCurrency,
                src =>
                    src.Tenant != null && src.Tenant.Settings != null
                        ? src.Tenant.Settings.PreferredCurrency
                        : DisplayCurrency.TRY
            )
            .Map(
                dest => dest.TenantAllowPublicProducts,
                src => src.Tenant != null && src.Tenant.Settings != null && src.Tenant.Settings.AllowPublicProducts
            )
            .Ignore(dest => dest.FixedCostInfo!);
    }
}
