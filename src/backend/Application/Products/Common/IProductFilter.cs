using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Filter contract shared by all product-related queries including trash.
/// Contains the audit trail and tenant/store scope filters common to every product query.
/// </summary>
public interface IProductAuditFilter
{
    int? StoreId { get; }
    int? TenantId { get; }
    DateTimeOffset? CreatedAfter { get; }
    DateTimeOffset? CreatedBefore { get; }
    int[]? CreatedByUserIds { get; }
    DateTimeOffset? LastModifiedAfter { get; }
    DateTimeOffset? LastModifiedBefore { get; }
    int[]? LastModifiedByUserIds { get; }
}

/// <summary>
/// Extended filter contract shared by product list and export queries.
/// Adds product-specific filters (state, category, sold data, pricing) on top of <see cref="IProductAuditFilter"/>.
/// Implemented by <see cref="KuyumSmart.Application.Products.GetProducts.GetProductsQuery"/> and
/// <see cref="KuyumSmart.Application.Products.Export.GetProductsExportQuery"/>.
/// </summary>
public interface IProductFilter : IProductAuditFilter
{
    string? ProductCode { get; }
    string? ProductName { get; }
    int? CategoryId { get; }
    ProductState? State { get; }
    bool? IsPublic { get; }
    PricingMode? PricingMode { get; }
    MetalType? MetalType { get; }
    Karat? Purity { get; }
    int[]? SoldByUserIds { get; }
    DateTimeOffset? SoldAfter { get; }
    DateTimeOffset? SoldBefore { get; }
    decimal? SoldPriceMin { get; }
    decimal? SoldPriceMax { get; }
    decimal? MeasurementValue { get; }
}
