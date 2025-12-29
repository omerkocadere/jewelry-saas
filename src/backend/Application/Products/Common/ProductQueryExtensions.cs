using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Extension methods for Product queries to centralize filtering logic.
/// </summary>
public static class ProductQueryExtensions
{
    /// <summary>
    /// Filters products to exclude those in trash (Deleted state).
    /// Use this in main product listings to show only active/draft/archived products.
    /// </summary>
    /// <remarks>
    /// CENTRALIZED LOGIC: If deletion states change (e.g., adding PendingDeletion),
    /// update only this method instead of multiple query files.
    /// </remarks>
    public static IQueryable<Product> ExcludeTrashed(this IQueryable<Product> query)
    {
        return query.Where(p => p.State != ProductState.Deleted);
    }

    /// <summary>
    /// Filters products to include only those in trash (Deleted state).
    /// Use this for trash/recycle bin views.
    /// </summary>
    public static IQueryable<Product> OnlyTrashed(this IQueryable<Product> query)
    {
        return query.Where(p => p.State == ProductState.Deleted);
    }
}
