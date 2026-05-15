using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Common filter contract shared by product list and export queries.
/// Implemented by <see cref="KuyumSmart.Application.Products.GetProducts.GetProductsQuery"/> and
/// <see cref="KuyumSmart.Application.Products.Export.GetProductsExportQuery"/>.
/// </summary>
public interface IProductFilter
{
    string? ProductCode { get; }
    int? CategoryId { get; }
    ProductState? State { get; }
    bool? IsPublic { get; }
    int? StoreId { get; }
    int? TenantId { get; }
    PricingMode? PricingMode { get; }
    MetalType? MetalType { get; }
    int[]? SoldByUserIds { get; }
    DateTimeOffset? SoldAfter { get; }
    DateTimeOffset? SoldBefore { get; }
    decimal? SoldPriceMin { get; }
    decimal? SoldPriceMax { get; }
}
