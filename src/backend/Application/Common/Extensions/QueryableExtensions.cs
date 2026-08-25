using System.Linq.Dynamic.Core;
using System.Linq.Expressions;

namespace KuyumSmart.Application.Common.Extensions;

// Fluent extensions for IQueryable to simplify filtering, sorting, and pagination
public static class QueryableExtensions
{
    public static IQueryable<T> WhereIf<T>(
        this IQueryable<T> query,
        bool condition,
        Expression<Func<T, bool>> predicate
    )
    {
        return condition ? query.Where(predicate) : query;
    }

    public static IQueryable<T> WhereIf<T>(this IQueryable<T> query, string? value, Expression<Func<T, bool>> predicate)
    {
        return !string.IsNullOrWhiteSpace(value) ? query.Where(predicate) : query;
    }

    public static IQueryable<T> WhereIf<T, TValue>(
        this IQueryable<T> query,
        TValue? value,
        Expression<Func<T, bool>> predicate
    )
        where TValue : struct
    {
        return value.HasValue ? query.Where(predicate) : query;
    }

    /// <summary>Applies the predicate only when the collection has at least one item — the multi-select filter
    /// shape (<c>ids is { Length: > 0 }</c> + <c>ids.Contains(...)</c>) that every list query with a "filter by N
    /// of these" control repeats. Null and empty both mean "no filter", so an empty selection never degenerates
    /// into <c>IN ()</c> (which matches nothing) — the bug the hand-written guard existed to avoid.</summary>
    public static IQueryable<T> WhereIf<T, TValue>(
        this IQueryable<T> query,
        IReadOnlyCollection<TValue>? values,
        Expression<Func<T, bool>> predicate
    )
    {
        return values is { Count: > 0 } ? query.Where(predicate) : query;
    }

    // Applies dynamic sorting using System.Linq.Dynamic.Core
    public static IQueryable<T> OrderBy<T>(this IQueryable<T> query, string? orderBy)
    {
        if (string.IsNullOrWhiteSpace(orderBy))
            return query;

        return DynamicQueryableExtensions.OrderBy(query, orderBy);
    }

    // Applies secondary sorting (for compound sorting)
    // Example: query.OrderBy("IsActive desc").ThenBy("Name")
    public static IQueryable<T> ThenBy<T>(this IOrderedQueryable<T> query, string? thenBy)
    {
        if (string.IsNullOrWhiteSpace(thenBy))
            return query;

        return DynamicQueryableExtensions.ThenBy(query, thenBy);
    }

    // Applies pagination with AsNoTracking for better performance
    public static Task<PaginatedList<TEntity>> PageByAsync<TEntity>(
        this IQueryable<TEntity> query,
        QueryParamsBase pagingParams,
        CancellationToken cancellationToken = default
    )
        where TEntity : class
    {
        return PaginatedList<TEntity>.CreateAsync(
            query.AsNoTracking(),
            pagingParams.PageNumberValue,
            pagingParams.PageSizeValue,
            cancellationToken
        );
    }

    /// <summary>
    /// Pages <paramref name="query"/> but counts <paramref name="countedOn"/> — for a projection
    /// whose per-row subqueries would make the COUNT pay for data nobody reads. Hand it the filtered
    /// entity query the projection was built from; the page itself still comes from the projection.
    /// </summary>
    public static async Task<PaginatedList<TDto>> PageByAsync<TDto, TSource>(
        this IQueryable<TDto> query,
        QueryParamsBase pagingParams,
        IQueryable<TSource> countedOn,
        CancellationToken cancellationToken = default
    )
        where TDto : class
    {
        var totalCount = await countedOn.CountAsync(cancellationToken);

        return await PaginatedList<TDto>.CreateAsync(
            query.AsNoTracking(),
            totalCount,
            pagingParams.PageNumberValue,
            pagingParams.PageSizeValue,
            cancellationToken
        );
    }

    // Projects entity queryable to DTO list with mapping and AsNoTracking
    public static Task<List<TDestination>> ProjectToListAsync<TDestination>(
        this IQueryable queryable,
        CancellationToken cancellationToken = default
    )
        where TDestination : class
    {
        return queryable.ProjectToType<TDestination>().AsNoTracking().ToListAsync(cancellationToken);
    }

    // Projects filtered/sorted entity queryable to paginated DTO list
    // Note: Uses non-generic IQueryable to allow single type parameter inference (like ProjectToListAsync)
    public static Task<PaginatedList<TDestination>> ProjectToPagedAsync<TDestination>(
        this IQueryable queryable,
        QueryParamsBase pagingParams,
        CancellationToken cancellationToken = default
    )
        where TDestination : class
    {
        var projectedQuery = queryable.ProjectToType<TDestination>().AsNoTracking();
        return PaginatedList<TDestination>.CreateAsync(
            projectedQuery,
            pagingParams.PageNumberValue,
            pagingParams.PageSizeValue,
            cancellationToken
        );
    }

    // ==================== SOFT DELETE EXTENSIONS ====================

    /// <summary>
    /// Includes soft-deleted entities in the query results by ignoring global query filters.
    /// Use this in admin panels or audit trails where deleted records need to be visible.
    /// </summary>
    /// <example>
    /// var allProducts = await context.Products
    ///     .WithDeleted()
    ///     .ToListAsync();
    /// </example>
    public static IQueryable<T> WithDeleted<T>(this IQueryable<T> query)
        where T : class, ISoftDeletable
    {
        return query.IgnoreQueryFilters([QueryFilters.SoftDelete]);
    }

    /// <summary>
    /// Returns only soft-deleted entities (IsDeleted = true).
    /// Useful for viewing recycle bin or deleted items list in admin panels.
    /// </summary>
    /// <example>
    /// var deletedProducts = await context.Products
    ///     .OnlyDeleted()
    ///     .ToListAsync();
    /// </example>
    public static IQueryable<T> OnlyDeleted<T>(this IQueryable<T> query)
        where T : class, ISoftDeletable
    {
        return query.IgnoreQueryFilters([QueryFilters.SoftDelete]).Where(x => x.IsDeleted);
    }

    /// <summary>
    /// Explicitly returns only active (non-deleted) entities.
    /// This is the default behavior but can be used for clarity in code.
    /// </summary>
    /// <example>
    /// var activeProducts = await context.Products
    ///     .WithDeleted()
    ///     .OnlyActive() // Override and show only active
    ///     .ToListAsync();
    /// </example>
    public static IQueryable<T> OnlyActive<T>(this IQueryable<T> query)
        where T : class, ISoftDeletable
    {
        return query.Where(x => !x.IsDeleted);
    }
}
