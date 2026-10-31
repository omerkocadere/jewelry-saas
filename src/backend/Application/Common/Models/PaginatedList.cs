namespace KuyumSmart.Application.Common.Models;

public class PaginatedList<T>(IReadOnlyCollection<T> items, int totalCount, int pageNumber, int pageSize)
{
    public int PageNumber { get; } = pageNumber;
    public int PageSize { get; set; } = pageSize;
    public int TotalPages { get; } = (int)Math.Ceiling(totalCount / (double)pageSize);
    public int TotalCount { get; } = totalCount;
    public bool HasPreviousPage => PageNumber > 1;
    public bool HasNextPage => PageNumber < TotalPages;

    public IReadOnlyCollection<T> Items { get; } = items;

    public PaginatedList<TResult> Map<TResult>(Func<T, TResult> mapper) =>
        new([.. Items.Select(mapper)], TotalCount, PageNumber, PageSize);

    /// <summary>The page, and the count of <paramref name="source"/> when the page cannot tell it.</summary>
    /// <remarks>
    /// A page short of full, with rows on it or the first, is the last: its rows and those of the pages before it are
    /// the total, so the count, another pass over every matching row, is not sent. A filtered list mostly fits one page,
    /// and the order list's worst search, a term that matches nothing, then reads the tenant's orders once, not twice.
    /// </remarks>
    public static async Task<PaginatedList<T>> CreateAsync(
        IQueryable<T> source,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default
    )
    {
        var items = await source.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        var count =
            items.Count < pageSize && (items.Count > 0 || pageNumber == 1)
                ? (pageNumber - 1) * pageSize + items.Count
                : await source.CountAsync(cancellationToken);

        return new PaginatedList<T>(items, count, pageNumber, pageSize);
    }

    /// <summary>
    /// The overload for a caller that has already counted — on a cheaper query than
    /// <paramref name="source"/>, typically the entity query behind a projection whose per-row
    /// subqueries a COUNT has no reason to pay for.
    /// </summary>
    public static async Task<PaginatedList<T>> CreateAsync(
        IQueryable<T> source,
        int totalCount,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default
    )
    {
        var items = await source.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);

        return new PaginatedList<T>(items, totalCount, pageNumber, pageSize);
    }
}
