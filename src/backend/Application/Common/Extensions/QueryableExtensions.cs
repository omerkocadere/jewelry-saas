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

    /// <summary>
    /// Sorts by the order the client asked for, in the columns the list offers (<paramref name="columns"/>),
    /// and makes the order total: unless the sort already names <paramref name="uniqueKey"/>, that key is added
    /// as its last.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="orderBy"/> is not a sort of <paramref name="columns"/> — which
    /// <c>SortValidationBehaviour</c> refuses first, so it means the handler passed other columns than the list
    /// declares in <c>SortableBy</c>.
    /// </exception>
    /// <remarks>
    /// <para><b>Only the list's own paths reach Dynamic LINQ</b> (<see cref="SortColumns.Translate"/>), never
    /// the client's text: what may be sorted by is <see cref="SortColumns"/>' to say.</para>
    ///
    /// <para><b>A page is a page of a total order, or it is not a page.</b> A list sorted by a column that
    /// repeats — a timestamp, a name, a weight — holds rows the database may hand back in any order, and in a
    /// different one on the next query: <c>OFFSET … FETCH</c> then shows one of them twice and another never.
    /// Whatever column the user clicked, the id ends the sort, and no caller has to remember it.</para>
    ///
    /// <para><b>The tie breaks the way the sort runs</b> — descending after a descending last key — so the
    /// same list read the other way round is its exact mirror, ties included.</para>
    ///
    /// <para>A projection with no <c>Id</c> names the column that tells its rows apart
    /// (<c>nameof(InventoryProductDto.ProductId)</c>); a sort written in LINQ ends in its own
    /// <c>ThenBy(x => x.Id)</c>.</para>
    /// </remarks>
    public static IQueryable<T> OrderBy<T>(
        this IQueryable<T> query,
        string? orderBy,
        SortColumns columns,
        string uniqueKey = "Id"
    )
    {
        if (string.IsNullOrWhiteSpace(orderBy))
            return query;

        return DynamicQueryableExtensions.OrderBy(query, TotalSort(orderBy, columns, uniqueKey));
    }

    /// <summary>
    /// <see cref="OrderBy{T}(IQueryable{T}, string?, SortColumns, string)"/> after a key of the list's own: the rows
    /// <paramref name="query"/> already ranks — the exact letters first, say — each run in the order the client asked for,
    /// made total the same way.
    /// </summary>
    public static IOrderedQueryable<T> ThenBy<T>(
        this IOrderedQueryable<T> query,
        string orderBy,
        SortColumns columns,
        string uniqueKey = "Id"
    ) => DynamicQueryableExtensions.ThenBy(query, TotalSort(orderBy, columns, uniqueKey));

    /// <summary><paramref name="orderBy"/> in the list's own paths, the unique key last unless it names it already.</summary>
    private static string TotalSort(string orderBy, SortColumns columns, string uniqueKey)
    {
        var sort =
            columns.Translate(orderBy)
            ?? throw new ArgumentException($"'{orderBy}' is not a sort this list offers.", nameof(orderBy));

        // The sort is the list's own text by now — "Path" or "Path desc", comma and space between — so its keys
        // are read off it: whether one of them is the unique key already, and which way the last one runs.
        var keys = sort.Split(", ");
        var namesUniqueKey = keys.Any(key => key.Split(' ')[0].Equals(uniqueKey, StringComparison.OrdinalIgnoreCase));

        if (!namesUniqueKey)
            sort += keys[^1].EndsWith(" desc", StringComparison.Ordinal) ? $", {uniqueKey} desc" : $", {uniqueKey}";

        return sort;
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
