using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>Extensions used across product query handlers.</summary>
public static class ProductQueryExtensions
{
    public static IQueryable<Product> ExcludeTrashed(this IQueryable<Product> query) =>
        query.Where(p => p.State != ProductState.Deleted);

    public static IQueryable<Product> OnlyTrashed(this IQueryable<Product> query) =>
        query.Where(p => p.State == ProductState.Deleted);

    /// <summary>
    /// Restricts to every non-deleted state — Draft (owner preview), Active, Sold (historical lookup),
    /// and Archived (retired, still owner-viewable). This is the owner's lookup set; public visibility is
    /// gated separately in <c>ScanProductQuery</c> (Active/Sold + public only), so widening it here does
    /// not expose Draft or Archived to non-owners.
    /// </summary>
    public static IQueryable<Product> OnlyScannable(this IQueryable<Product> query) =>
        query.Where(p =>
            p.State == ProductState.Draft
            || p.State == ProductState.Active
            || p.State == ProductState.Sold
            || p.State == ProductState.Archived
        );

    /// <summary>
    /// Applies filters shared by all product queries: tenant/store scope and audit trail date/user filters.
    /// Used by both the active product list and the trash query.
    /// </summary>
    public static IQueryable<Product> ApplyAuditFilters(this IQueryable<Product> query, IProductAuditFilter filter) =>
        query
            .WhereIf(filter.StoreId, p => p.StoreId == filter.StoreId!.Value)
            .WhereIf(filter.TenantId, p => p.TenantId == filter.TenantId!.Value)
            .WhereIf(filter.CreatedAfter, p => p.Created >= filter.CreatedAfter!.Value)
            .WhereIf(filter.CreatedBefore, p => p.Created < filter.CreatedBefore!.Value.AddDays(1))
            // The Contains overload skips the filter for null/empty. No `!= null` guard on the nullable audit
            // columns either: SQL's IN never matches NULL, so a system-written row is already excluded.
            .WhereIf(filter.CreatedByUserIds, p => filter.CreatedByUserIds!.Contains(p.CreatedBy!.Value))
            .WhereIf(filter.LastModifiedAfter, p => p.LastModified >= filter.LastModifiedAfter!.Value)
            .WhereIf(filter.LastModifiedBefore, p => p.LastModified < filter.LastModifiedBefore!.Value.AddDays(1))
            .WhereIf(
                filter.LastModifiedByUserIds,
                p => filter.LastModifiedByUserIds!.Contains(p.LastModifiedBy!.Value)
            );

    /// <summary>
    /// Applies all standard product filters from <paramref name="filter"/> to the query.
    /// Pass the pre-fetched conversion multipliers; they are only used when
    /// <see cref="IProductFilter.SoldPriceMin"/> or <see cref="IProductFilter.SoldPriceMax"/> is set.
    /// </summary>
    public static IQueryable<Product> ApplyProductFilters(
        this IQueryable<Product> query,
        IProductFilter filter,
        decimal tryRateVal,
        decimal usdRateVal,
        decimal eurRateVal
    ) =>
        query
            .ApplyAuditFilters(filter)
            .WhereIf(filter.ProductCode, p => p.Code.Contains(filter.ProductCode!))
            .WhereIf(filter.ProductName, p => p.ProductName != null && p.ProductName.Contains(filter.ProductName!))
            .WhereIf(filter.CategoryId, p => p.CategoryId == filter.CategoryId!.Value)
            .WhereIf(filter.State, p => p.State == filter.State!.Value)
            .WhereIf(filter.IsPublic, p => p.IsPublic == filter.IsPublic!.Value)
            .WhereIf(filter.PricingMode, p => p.PricingMode == filter.PricingMode!.Value)
            // MetalType and Purity only mean anything for GramBased pricing; that check is shared
            // rather than repeated per-filter so it appears once in the generated SQL.
            .WhereIf(
                filter.MetalType is not null || filter.Purity is not null,
                p => p.PricingMode == PricingMode.GramBased
            )
            .WhereIf(filter.MetalType, p => p.MetalType == filter.MetalType!.Value)
            .WhereIf(filter.Purity, p => p.Purity == filter.Purity!.Value)
            .WhereIf(filter.SoldByUserIds, p => filter.SoldByUserIds!.Contains(p.SoldByUserId!.Value))
            .WhereIf(filter.SoldAfter, p => p.SoldAt >= filter.SoldAfter!.Value)
            .WhereIf(filter.SoldBefore, p => p.SoldAt < filter.SoldBefore!.Value.AddDays(1))
#pragma warning disable S3358 // EF LINQ expression trees require flat ternary chains
            .WhereIf(
                filter.SoldPriceMin,
                p =>
                    (
                        p.SoldCurrencyCode == DisplayCurrency.USD ? p.SoldPrice * usdRateVal
                        : p.SoldCurrencyCode == DisplayCurrency.EUR ? p.SoldPrice * eurRateVal
                        : p.SoldPrice * tryRateVal
                    ) >= filter.SoldPriceMin!.Value
            )
            .WhereIf(
                filter.SoldPriceMax,
                p =>
                    (
                        p.SoldCurrencyCode == DisplayCurrency.USD ? p.SoldPrice * usdRateVal
                        : p.SoldCurrencyCode == DisplayCurrency.EUR ? p.SoldPrice * eurRateVal
                        : p.SoldPrice * tryRateVal
                    ) <= filter.SoldPriceMax!.Value
            )
            .WhereIf(filter.MeasurementValue, p => p.MeasurementValue == filter.MeasurementValue!.Value);
#pragma warning restore S3358
}
