using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>Extensions used across product query handlers.</summary>
public static class ProductQueryExtensions
{
    public static IQueryable<Product> ExcludeTrashed(this IQueryable<Product> query) =>
        query.Where(p => p.State != ProductState.Deleted);

    public static IQueryable<Product> OnlyTrashed(this IQueryable<Product> query) =>
        query.Where(p => p.State == ProductState.Deleted);
}
